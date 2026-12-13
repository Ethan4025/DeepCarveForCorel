using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Tools;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The DeepCarve Shape Builder docker (Addon\AppUI.xslt, its own WebView2): shows ui\shapebuilder.html and answers the
    /// page's calls (docs\ShapeBuilder_Bridge.md; <see cref="SbHost"/>). Opens floating and large the first time. While it
    /// floats, the page's dockMode message makes it large while a stone is built and small again after Put in CorelDRAW;
    /// a docked docker is never resized (CorelDRAW has no call for that), only the page changes.
    /// </summary>
    public sealed class ShapeBuilderDocker : UserControl
    {
        public const string DockerGuid = "493d68a7-b987-4997-b6f3-2196916ba016";
        private const string PlacedKey = "shapebuilder.placed";
        private const string PageUrl = "https://deepcarve.local/shapebuilder.html";

        private static ShapeBuilderDocker _newest;
        private static JObject _pendingEdit;

        private readonly TextBlock _status;
        private WebView2 _web;
        private bool _started, _ready;
        private string _lastSettings, _lastOrder;
        private bool? _lastSignedIn;
        private bool _lastAdmin;
        private DispatcherTimer _settingsTimer;
        private CoreWebView2 _core;
        private CoreWebView2Environment _env;
        private bool _gaveSession;     // this docker's browser was given to the DeepCarve session (AttachSession)

        public ShapeBuilderDocker() : this(null) { }

        public ShapeBuilderDocker(object app)
        {
            DockerUI.UseAddonFolder();
            ToolKit.Use(app);
            try { Workspace.DeepCarveMenu.Register(app); }   // the DeepCarve menu works with only this docker open
            catch (Exception ex) { Log.Write("shape builder: DeepCarve menu not registered: " + ex.Message); }
            Background = Brushes.White;
            MinWidth = 380; MinHeight = 360;
            Width = double.NaN; Height = double.NaN;
            HorizontalAlignment = HorizontalAlignment.Stretch; VerticalAlignment = VerticalAlignment.Stretch;
            _status = new TextBlock { Text = "Loading the Shape Builder…", Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80)) };
            Content = _status;
            FloatKeeper.Watch(this, "shape builder");   // floating: kept inside CorelDRAW's window (never docked ones)
            CrashGuard.Watch(this);                       // crash review 2026-12-09: the safety net's note shows over this docker
            Loaded += async (s, e) =>
            {
                // crash review 2026-12-09: nothing here may end CorelDRAW (an async void handler's error has no catcher)
                try
                {
                    _newest = this;
                    PlaceOnce();
                    if (_started)
                    {
                        // shown again (or moved between docked and floating): the sign-in may use this browser again
                        if (_core != null && _env != null) AttachSession(_core, _env);
                        Rehook();
                        Flush();
                        return;
                    }
                    await StartAsync();
                }
                catch (Exception ex) { CrashGuard.Caught("shape builder: opening the docker", ex, this); }
            };
            // closed or moved: the DeepCarve session must not keep reading cookies through this browser (it may be gone),
            // and CorelDRAW's and the add-on's news are no longer heard (the settings timer stops too)
            Unloaded += (s, e) =>
            {
                DetachSession();
                Unhook();
            };
        }

        // ------------------------------------------------------------------ opening

        /// <summary>
        /// Opens the Shape Builder docker. "edit" (the menu, the Shapes drop-down) also
        /// opens the selected stone for editing when one is selected.
        /// </summary>
        public static void Show(string what = null)
        {
            if (string.Equals(what, "edit", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var sel = JObject.FromObject(SbDraw.Load());
                    if (sel["stone"] != null && sel["stone"].Type != JTokenType.Null) _pendingEdit = sel;
                }
                catch (Exception ex) { Log.Write("shape builder: the selection was not read: " + ex.Message); }
            }
            try { ToolKit.App?.FrameWork.ShowDocker(DockerGuid); }
            catch (Exception ex) { Log.Write("shape builder: docker not shown: " + ex.Message); }
            _newest?.Flush();
            // owner, 2026-12-09: the drawing's own stones (SbProject) open in the builder when it is opened
            _newest?.ProjectSoon();
        }

        public static bool Visible
        {
            get { try { return ToolKit.App != null && ToolKit.App.FrameWork.IsDockerVisible(DockerGuid); } catch { return false; } }
        }

        /// <summary>Sends news to the page: { type: "event", panel: "sb", name, payload }.</summary>
        public static void Push(string name, object payload) => _newest?.Post(new { type = "event", panel = "sb", name, payload });

        private void Flush()
        {
            if (!_ready) return;
            var edit = _pendingEdit; _pendingEdit = null;
            if (edit != null) Post(new { type = "event", panel = "sb", name = "edit", payload = edit });
        }

        // ------------------------------------------------------------------ the page

        private async Task StartAsync()
        {
            if (_started) return;
            _started = true;
            try
            {
                var folder = DockerUI.Folder;
                WebHost.EnsureLoader(folder);
                // the same browser data as the other DeepCarve dockers (the DeepCarve sign-in lives there)
                var userData = WebHost.UserData();

                _web = new WebView2();
                Content = _web;
                var env = await WebHost.CreateAsync(userData);
                await _web.EnsureCoreWebView2Async(env);
                var core = _web.CoreWebView2;
                CrashGuard.WatchWeb(core, "shape builder");
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.SetVirtualHostNameToFolderMapping("deepcarve.local", Path.Combine(folder, "ui"), CoreWebView2HostResourceAccessKind.Allow);
                MapLibraries(core);
                FillRoots();
                // the granite pictures the drawing is filled with (owner, 2026-12-09: on dcart.local, a host NOT mapped to a
                // folder, or WebView2 never asks this handler; sent with CORS so the 3D view can use them)
                core.AddWebResourceRequestedFilter(SbGranites.FillsPrefix + "*", CoreWebView2WebResourceContext.All);
                // owner, 2026-12-08: the face pages' design pictures for the builder's own 3D view (Proof3DArt, read only)
                core.AddWebResourceRequestedFilter(Proof3D.Proof3DArt.UrlPrefix + "*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += (s, e) =>
                {
                    string uri = null;
                    try { uri = e.Request.Uri; } catch { }
                    if (uri != null && uri.StartsWith(Proof3D.Proof3DArt.UrlPrefix, StringComparison.OrdinalIgnoreCase)) Proof3D.Proof3DArt.Respond(e, env, uri);
                    else ServeFill(e, env);
                };
                core.NavigationStarting += (s, e) =>
                {
                    if (!e.Uri.StartsWith("https://deepcarve.local/", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
                };
                core.NewWindowRequested += (s, e) => { e.Handled = true; };
                core.WebMessageReceived += (s, e) =>
                {
                    string text = null;
                    try { text = e.TryGetWebMessageAsString(); } catch { }
                    if (text != null) Dispatcher.BeginInvoke(new Action(() => Handle(text)));
                };

                _core = core; _env = env;
                AttachSession(core, env);
                if (IsLoaded) Hook();
                // started once per docker: the shared folder's watcher and the Gemstone granites (both run once at most)
                SbStore.Watch();
                SbGranites.AutoImport(r =>
                {
                    if (r == null || !r.Changed) return;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { FillsLibrary.All(true); ToolsDocker.Push("fills", "library", null); } catch { }
                        Post(new { type = "event", panel = "sb", name = "granites", payload = new { changed = true } });
                    }));
                });
                core.Navigate(PageUrl);
                Log.Write("shape builder docker started");
            }
            catch (Exception ex)
            {
                Log.Write("shape builder docker failed: " + ex);
                _status.Text = "The Shape Builder could not start.\n\n" + ex.Message + "\n\nDetails: " + Log.FilePath;
                Content = _status;
            }
        }

        private string _mappedOwn;

        // dclib.local = the DeepCarve folder (its Granite Fills and Granite Textures included): thumbnails only
        private void MapLibraries(CoreWebView2 core)
        {
            WebHost.MapOwnFolder(core, ref _mappedOwn);
        }

        /// <summary>
        /// Bridge 3.12: https://dcart.local/fills/{dc|textures}/{folder}/{file} streams one granite picture (.fil, a JPEG)
        /// from DeepCarve's own granite library or the Granite Textures folder, read only (SbGranites.FillFile checks the path
        /// stays inside those folders and is a finish picture), and since 2026-12-10 /fills/steeled-textures|steeled-dc/{folder}/
        /// Steeled.fil, a Steeled picture DeepCarve made (FillsSteeled; that exact name only). Anything else under /fills/ is 404.
        /// </summary>
        private void ServeFill(CoreWebView2WebResourceRequestedEventArgs e, CoreWebView2Environment env)
        {
            string uri;
            try
            {
                uri = e.Request.Uri;
                if (!uri.StartsWith(SbGranites.FillsPrefix, StringComparison.OrdinalIgnoreCase)) return;
                if (!string.Equals(e.Request.Method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    e.Response = env.CreateWebResourceResponse(null, 405, "Method Not Allowed", "");
                    return;
                }
            }
            catch (Exception ex) { Log.Write("shape builder: granite picture not served: " + ex.Message); return; }
            // no disk work on CorelDRAW's thread: the roots are remembered (FillRoots), the path check and the read run in the
            // background, so an offline library folder cannot freeze CorelDRAW. The answer is made back on this thread
            // (owner's log 2026-12-09 09:27:19: "CoreWebView2 members can only be accessed from the UI thread", WebServe).
            string own = _fillOwn, textures = _fillTextures, steeled = _fillSteeled, made = _fillMade;
            WebServe.Deferred(Dispatcher, e, env, () => WebServe.ReadAll(SbGranites.FillFile(uri, own, textures, steeled, made), MaxFillBytes),
                SbGranites.FillHeaders, Proof3D.Proof3DArt.AllowPage, () => _web != null && _core != null, "shape builder: granite picture");
        }

        // a granite picture bigger than this is not served (the face keeps the builder's own look)
        private const long MaxFillBytes = 64L * 1024 * 1024;
        private volatile string _fillOwn, _fillTextures, _fillSteeled, _fillMade;

        // the two granite library roots, worked out on CorelDRAW's thread at start and when the folder settings change
        private void FillRoots()
        {
            try { _fillOwn = FillsLibrary.OwnRoot; } catch { _fillOwn = null; }
            try { _fillTextures = SbGranites.TexturesFolder; } catch { _fillTextures = null; }
            // owner, 2026-12-10: the Steeled pictures DeepCarve makes (FillsSteeled), served by their exact name only
            try { _fillSteeled = FillsSteeled.Root; } catch { _fillSteeled = null; }
            // owner, 2026-12-12: the Sawn and Rock Pitch pictures DeepCarve makes (FillsMade), by their exact names only
            try { _fillMade = FillsMade.Root; } catch { _fillMade = null; }
        }

        /// <summary>
        /// The DeepCarve sign-in is read through a browser the session is given by the main DeepCarve docker. When that
        /// docker has not been opened in this CorelDRAW session, this docker's browser (same data folder, same sign-in)
        /// is given instead, so prices work with only the Shape Builder open. Nothing about the sign-in is read here.
        /// </summary>
        private void AttachSession(CoreWebView2 core, CoreWebView2Environment env)
        {
            try
            {
                AddonRuntime.EnsureStarted();
                var session = AddonRuntime.Session;
                if (session == null) return;
                bool attached = session.HasBrowser;
                if (!attached) { session.Attach(core, env, RootWindow); _gaveSession = true; }
            }
            catch (Exception ex) { Log.Write("shape builder: sign-in not attached: " + ex.GetType().Name); }
        }

        /// <summary>
        /// Takes this docker's browser back from the DeepCarve session when it was given in <see cref="AttachSession"/>
        /// (DeepCarveSession.Detach only clears it while the session still holds this very browser, so the main
        /// DeepCarve docker's browser is never touched). The sign-in is kept while it is valid; the main docker (or this
        /// one, shown again) gives the session a browser again.
        /// </summary>
        private void DetachSession()
        {
            if (!_gaveSession || _core == null) return;
            try
            {
                AddonRuntime.Session?.Detach(_core);
                _gaveSession = false;
                Log.Write("shape builder: sign-in browser given back");
            }
            catch (Exception ex) { Log.Write("shape builder: sign-in not detached: " + ex.GetType().Name); }
        }

        // ------------------------------------------------------------------ news the page wants
        // selection, order, sign-in, settings, the shared folder, the library folders: heard while the docker is loaded
        // (Hook on start and on Loaded, Unhook on Unloaded), so a closed or replaced docker is not kept alive by them

        private bool _hooked;
        private IDeepCarveClient _client;   // the connection whose news this docker hears (null: none yet)
        private bool _openWhenUnhooked;     // the subscription lock when the news stopped (told again if it changed meanwhile)

        private void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            DocumentEvents.SelectionChanged += OnSelection;
            DocumentEvents.Activated += OnDocument;
            DocumentEvents.Opened += OnOpened;
            DocumentEvents.AfterSave += OnDocumentFile;
            DocumentEvents.Closing += OnClosing;
            // owner, 2026-12-08: the drawing's edits, so the builder's 3D view shows the face designs by themselves
            if (_watch == null)
                _watch = new DrawingWatch(Dispatcher, () => _ready && _newest == this && _web?.CoreWebView2 != null,
                    () => Post(new { type = "event", panel = "sb", name = "drawing", payload = new { } }), "shape builder");
            _watch.Listen(true);
            try
            {
                _client = AddonRuntime.Client;
                if (_client != null) _client.ConnectionChanged += OnConnection;
            }
            catch (Exception ex) { _client = null; Log.Write("shape builder: sign-in news not followed: " + ex.Message); }
            SubscriptionLock.Changed += OnSubscription;
            SbStore.Changed += OnStore;
            ToolPaths.FoldersChanged += OnFolders;
            // the Settings page has no change news: the page's settings are looked at every few seconds (cheap)
            if (_settingsTimer == null)
                _settingsTimer = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, (s, e) => SettingsMaybeChanged(), Dispatcher);
            _settingsTimer.Start();
        }

        private void Unhook()
        {
            if (!_hooked) return;
            _hooked = false;
            DocumentEvents.SelectionChanged -= OnSelection;
            DocumentEvents.Activated -= OnDocument;
            DocumentEvents.Opened -= OnOpened;
            DocumentEvents.AfterSave -= OnDocumentFile;
            DocumentEvents.Closing -= OnClosing;
            try { _watch?.Listen(false); } catch { }
            try { if (_client != null) _client.ConnectionChanged -= OnConnection; } catch { }
            _client = null;
            SubscriptionLock.Changed -= OnSubscription;
            SbStore.Changed -= OnStore;   // a closed docker no longer hears the shared folder
            ToolPaths.FoldersChanged -= OnFolders;
            _settingsTimer?.Stop();
            _projectRetry?.Stop();
            _openWhenUnhooked = SubscriptionLock.IsOpen;
        }

        // loaded again after an Unloaded: the news is heard again, and what was missed meanwhile is caught up
        // (the settings and the admin switch catch up on the timer's next look)
        private void Rehook()
        {
            if (_hooked) return;
            Hook();
            OnStore("types"); OnStore("defs"); OnStore("rules");    // the folder is listed again for what changed while it was closed
            OnFolders(null);
            OnSelection();
            OrderMaybeChanged();
            if (SubscriptionLock.IsOpen != _openWhenUnhooked) _lastSignedIn = null;
            SignInMaybeChanged();
        }

        // the drawing's edits (DrawingWatch, owner 2026-12-08): heard while the docker is loaded
        private DrawingWatch _watch;

        // owner, 2026-12-08: the face design pictures switch pages and documents while they are made (Proof3DArt.Export): those
        // switches are not the owner's, so the page is not told about them
        private void OnSelection() { if (_newest == this && !Proof3D.Proof3DArt.Exporting) Post(new { type = "selection" }); }
        private void OnDocument(global::Corel.Interop.VGCore.Document d) { if (!Proof3D.Proof3DArt.Exporting) { OrderMaybeChanged(); ProjectSoon(false); } }
        private void OnDocumentFile(global::Corel.Interop.VGCore.Document d, string file) => OrderMaybeChanged();
        private void OnOpened(global::Corel.Interop.VGCore.Document d, string file) { OrderMaybeChanged(); if (!Proof3D.Proof3DArt.Exporting) ProjectSoon(); }

        // ------------------------------------------------------------------ the drawing's own stones (SbProject)

        private bool _projectQueued, _projectForce;
        private global::Corel.Interop.VGCore.Document _projectDoc;   // the drawing the page was last told about

        /// <summary>
        /// owner, 2026-12-09 ("the shape builder does not read the file from the artboard on opening"): the page is told
        /// which Shape Builder stones the drawing in front holds ("project" event, SbProject.PageEvent), when the builder
        /// opens, when a drawing is opened and when another drawing comes to the front. Read only: nothing is written to
        /// the drawing (it stays clean). Not while the 3D picture export switches drawings, not before the page is ready
        /// (hello sends it then). Several news at once are read once.
        /// </summary>
        internal void ProjectSoon(bool force = true)
        {
            if (force) _projectForce = true;
            if (_projectQueued) return;
            _projectQueued = true;
            Dispatcher.BeginInvoke(new Action(() => CrashGuard.Safe("shape builder: project news", () =>
            {
                _projectQueued = false;
                if (!_ready || _newest != this) return;
                if (Proof3D.Proof3DArt.Exporting || ToolKit.Running)
                {
                    // a DeepCarve command (or the 3D picture export) is running: the news is kept (the force flag stays)
                    // and read again once it has ended, so the drawing's stones are never silently dropped
                    if (!_projectRetryLogged) { _projectRetryLogged = true; Log.Write("shape builder: project read put off while a command runs; read again after it"); }
                    ProjectRetry();
                    return;
                }
                _projectRetryLogged = false;
                bool forced = _projectForce; _projectForce = false;
                global::Corel.Interop.VGCore.Document d = null;
                try { d = ToolKit.App?.ActiveDocument; } catch { }
                // the same drawing coming to the front again is not read again (the page knows it; Put/Update read it themselves)
                if (!forced && d != null && DocumentEvents.Same(d, _projectDoc)) return;
                _projectDoc = d;
                try { Post(new { type = "event", panel = "sb", name = "project", payload = SbProject.PageEvent(d) }); }
                catch (Exception ex) { Log.Write("shape builder: project not sent to the page: " + ex.Message); }
            })), DispatcherPriority.Background);
        }
        private DispatcherTimer _projectRetry;
        private bool _projectRetryLogged;
        // the read put off by a running command is tried again a moment later (until the command has ended)
        private void ProjectRetry()
        {
            if (_projectRetry == null)
            {
                _projectRetry = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(400) };
                _projectRetry.Tick += (s, e) => CrashGuard.Safe("shape builder: project read again", () => { _projectRetry.Stop(); if (_ready && _newest == this) ProjectSoon(false); });
            }
            _projectRetry.Stop();
            _projectRetry.Start();
        }
        private void OnClosing(global::Corel.Interop.VGCore.Document d) => Dispatcher.BeginInvoke(new Action(OrderMaybeChanged), DispatcherPriority.Background);
        // crash review 2026-12-09: the sign-in news may come on any thread; what it sets off runs on CorelDRAW's, guarded
        private void OnConnection(object s, EventArgs e)
        {
            try { Dispatcher.BeginInvoke(new Action(() => CrashGuard.Safe("shape builder: sign-in news", SignInMaybeChanged))); }
            catch (Exception ex) { Log.Write("shape builder: sign-in news not taken: " + ex.Message); }
        }
        // the subscription lock changed: the page is told with the same signin event (it carries locked)
        private void OnSubscription() => Dispatcher.BeginInvoke(new Action(() => CrashGuard.Safe("shape builder: subscription news", () => { _lastSignedIn = null; SignInMaybeChanged(); })));
        private void OnStore(string coll) { if (_newest == this) Post(new { type = "event", panel = "sb", name = "store", payload = new { coll } }); }

        // a folder changed on the Settings page: the granite roots and the library address follow it
        private void OnFolders(string key)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { FillRoots(); var c = _web?.CoreWebView2; if (c != null) MapLibraries(c); }
                catch (Exception ex) { Log.Write("shape builder: library folders not mapped again: " + ex.Message); }
            }));
        }

        private void SettingsMaybeChanged()
        {
            if (!_ready) return;
            try { AdminMaybeChanged(); } catch (Exception ex) { Log.Write("shape builder: admin switch not read: " + ex.Message); }
            try
            {
                var s = ShapeBuilderTools.PageSettings();
                var json = JsonConvert.SerializeObject(s);
                if (json == _lastSettings) return;
                bool first = _lastSettings == null;
                _lastSettings = json;
                if (first) return;
                SbStore.Watch();
                Post(new { type = "event", panel = "sb", name = "settings", payload = new { settings = s } });
            }
            catch (Exception ex) { Log.Write("shape builder: settings not read: " + ex.Message); }
        }

        private void OrderMaybeChanged()
        {
            if (!_ready) return;
            try
            {
                var o = SbHost.OrderNow();
                var json = JsonConvert.SerializeObject(o);
                if (json == _lastOrder) return;
                _lastOrder = json;
                Post(new { type = "event", panel = "sb", name = "order", payload = new { order = o } });
            }
            catch (Exception ex) { Log.Write("shape builder: order not read: " + ex.Message); }
        }

        private void SignInMaybeChanged()
        {
            bool now = SbPricing.SignedIn;
            // a new sign-in reads DeepCarve's price lists again (owner, 2026-12-07); in the background, no CorelDRAW reads
            if (SbPricing.NoteSignIn(now)) _ = SbPricing.WarmListsAsync();
            if (_lastSignedIn == now) return;
            _lastSignedIn = now;
            if (_ready) Post(new { type = "event", panel = "sb", name = "signin", payload = new { signedIn = now, admin = ShapeBuilderTools.Admin, locked = !SubscriptionLock.IsOpen } });
        }

        // the account's Admin rights changed (role or pricing settings permission): the page shows or hides its Admin switch (signin event)
        private void AdminMaybeChanged()
        {
            bool now = ShapeBuilderTools.Admin;
            if (now == _lastAdmin) return;
            _lastAdmin = now;
            if (_ready) Post(new { type = "event", panel = "sb", name = "signin", payload = new { signedIn = SbPricing.SignedIn, admin = now, locked = !SubscriptionLock.IsOpen } });
        }

        // crash review 2026-12-09 (0.1.5): the page's message runs whole inside one catch, so no error in it (before or
        // after the call itself: a setting read, a cast of the page's message, a window resize) can end CorelDRAW
        private async void Handle(string text)
        {
            try { await HandleAsync(text); }
            catch (Exception ex) { CrashGuard.Caught("shape builder: a page message", ex, this); }
        }

        // a drawing action of the page is running (SbHost.TouchesDrawing): a second one is not started inside it
        private bool _drawingCall;

        // {type:"call", id, panel, action, args} -> {type:"reply", id, ok, result | error, stop}
        private async Task HandleAsync(string text)
        {
            JObject msg;
            try { msg = JObject.Parse(text); } catch { return; }
            var type = msg["type"]?.Type == JTokenType.String ? (string)msg["type"] : null;
            switch (type)
            {
                case "ready":
                    _ready = true;
                    _lastSettings = JsonConvert.SerializeObject(ShapeBuilderTools.PageSettings());
                    _lastOrder = JsonConvert.SerializeObject(SbHost.OrderNow());
                    _lastSignedIn = SbPricing.SignedIn;
                    _lastAdmin = ShapeBuilderTools.Admin;
                    Flush();
                    ProjectSoon();
                    return;
                case "openSettings":
                    ToolsDocker.OpenSettings((string)msg["section"] ?? "shapebuilder");
                    return;
                case "signIn":            // the Sign in button of the "locked" note: the DeepCarve docker's sign-in
                    SubscriptionLock.SignIn();
                    return;
                case "openHelp":
                    {
                        var article = ((string)msg["article"] ?? "shape-builder").Trim();
                        if (!System.Text.RegularExpressions.Regex.IsMatch(article, "^[a-z0-9-]{1,60}$")) article = "shape-builder";
                        ToolsDocker.Show("help/" + article);
                        return;
                    }
                case "dockMode":        // open large while a stone is built, small after Put in CorelDRAW (floating only)
                    DockMode((string)msg["mode"] == "small");
                    return;
                case "call":
                    break;
                default:
                    return;
            }
            // the page's own words only when they are words (a number or an object there never throws a cast)
            string Text(string key) => msg[key]?.Type == JTokenType.String ? (string)msg[key] : null;
            var id = Text("id");
            var panel = Text("panel") ?? "sb";
            var action = Text("action") ?? "";
            var args = msg["args"] as JObject ?? new JObject();
            // The Shape Builder needs an active DeepCarve subscription: only "hello" is answered when locked (it says so
            // with locked: true); every other action is refused with the plain message. Opening the docker stays allowed.
            if (!(panel == "sb" && action == "hello") && !SubscriptionLock.Open(out var why))
            {
                Post(new { type = "reply", id, ok = false, error = why, stop = true, locked = true });
                return;
            }
            IDisposable trail = null;
            bool drawing = panel != "sb" || SbHost.TouchesDrawing(action), mine = false;
            try
            {
                object result;
                // crash review (owner 2026-12-09: CorelDRAW closed when the 3D view read a face design just after a face link
                // copy): no faceArt, automatic or the user's own (switch to 3D, Update; review 2026-12-09), runs inside the
                // dispatch that carried the page's message; it waits until CorelDRAW is idle (every message before it
                // handled), then SbHost.FaceArt checks Proof3DSteps.RunGate
                if (panel == "sb" && (action == "faceArt" || action == "faceArtPicture"))
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                // crash review 2026-12-09 (0.1.5): one drawing action at a time. A dialog or a CorelDRAW call that lets
                // messages run (Update's question, Export 3D's save window) must not start a second Update, link or 3D read
                // inside the first; a faceArt then answers busy (the page asks again), anything else a plain note
                if (drawing && _drawingCall)
                {
                    Log.Write("shape builder: " + action + " not started inside another drawing action");
                    if (panel == "sb" && action == "faceArt") { Post(new { type = "reply", id, ok = true, result = new { busy = true, wait = "busy" } }); return; }
                    throw new ToolStop("DeepCarve is still busy with the last step. Try again in a moment.");
                }
                if (drawing) { _drawingCall = true; mine = true; }
                // crash review 2026-12-09 (0.1.5): the action is kept (CrashGuard: one log line, last-action-<pid>.txt), so
                // the next start can say what DeepCarve was doing if CorelDRAW closes; after the busy check (review
                // 2026-12-09): a refused action is not one that ran
                trail = CrashGuard.Begin("shape builder", panel == "sb" ? action : panel + "." + action);
                if (panel == "sb") result = await SbHost.Call(action, args);
                else
                {
                    var p = ToolPanels.Find(panel);
                    if (p == null) throw new ToolStop("This panel is not available.");
                    result = p.Handle(action, args);
                }
                Post(new { type = "reply", id, ok = true, result });
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                if (inner is AggregateException agg && agg.InnerException != null) inner = agg.InnerException;
                if (!(inner is ToolStop)) { Log.Write("shape builder: " + action + " failed: " + inner); ToolKit.Redraw(); }
                Post(new { type = "reply", id, ok = false, error = inner is ToolStop ? inner.Message : "This did not work (details in the log). Try again.", stop = inner is ToolStop });
            }
            finally
            {
                if (mine) _drawingCall = false;
                trail?.Dispose();
            }
        }

        private void Post(object o)
        {
            try
            {
                var json = JsonConvert.SerializeObject(o);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { _web?.CoreWebView2?.PostWebMessageAsString(json); }
                    catch (Exception ex) { Log.Write("shape builder: post failed: " + ex.Message); }
                }));
            }
            catch (Exception ex) { Log.Write("shape builder: message not made for the page: " + ex.Message); }
        }

        // ------------------------------------------------------------------ floating and large, the first time

        private IntPtr RootWindow() => WebHost.RootWindow(this);

        /// <summary>
        /// The first time the docker opens (setting "shapebuilder.placed" not yet 1), it is taken out of CorelDRAW's docker
        /// area into a window of its own and made large (about 80% of CorelDRAW's window area, centred). CorelDRAW keeps
        /// where the user puts it after that (FloatKeeper keeps it inside CorelDRAW's window, below its title bar). The UI config has no float or size for a docker, so this is done here, once.
        /// </summary>
        private void PlaceOnce()
        {
            if (ToolSettings.Switch(PlacedKey, false)) return;
            var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(500) };
            int tries = 0;
            timer.Tick += (s, e) =>
            {
                tries++;
                try
                {
                    if (Float() || tries >= 6)
                    {
                        timer.Stop();
                        ToolSettings.SetSwitch(PlacedKey, true);
                    }
                }
                catch (Exception ex) { timer.Stop(); ToolSettings.SetSwitch(PlacedKey, true); Log.Write("shape builder: not placed: " + ex.Message); }
            };
            timer.Start();
        }

        // true when done (floating and sized)
        private bool Float()
        {
            var root = RootWindow();
            if (root == IntPtr.Zero) return false;
            var main = ToolKit.MainWindow;
            if (main == IntPtr.Zero)
            {
                // CorelDRAW's own window is not known: never resize anything (it could be CorelDRAW itself)
                Log.Write("shape builder: CorelDRAW's window is not known; the docker is left where it is");
                return true;
            }
            if (IsCorelFrame(root, main))
            {
                // docked: ask CorelDRAW for a window of its own (the frame-window calls, late-bound: they differ by version).
                // FrameWork's view hosts hold document views, not dockers, so this most likely finds nothing and the
                // docker stays docked where AppUI.xslt puts it.
                if (!FloatThroughCorel()) { Log.Write("shape builder: the docker could not be floated; it stays docked"); return true; }
                return false;   // looked at again on the next tick, once the new window exists
            }
            // a floating docker's window is owned by CorelDRAW; a window with no owner is a main window: never resized
            if (GetWindow(root, 4 /* GW_OWNER */) == IntPtr.Zero)
            {
                Log.Write("shape builder: the docker's window has no owner; it is left as it is");
                return true;
            }
            MakeLarge(root);
            return true;
        }

        // the window is CorelDRAW's main window, or one of its frame windows (documents and docked dockers live there)
        private static bool IsCorelFrame(IntPtr root, IntPtr main) => WindowFitNative.IsCorelFrame(root, main);

        private static bool FloatThroughCorel()
        {
            try
            {
                dynamic fw = ToolKit.App.FrameWork;
                foreach (dynamic frame in fw.FrameWindows)
                    foreach (dynamic host in frame.ViewHosts)
                        foreach (dynamic view in host.Views)
                        {
                            string vid = null;
                            try { vid = (string)view.ID; } catch { }
                            if (vid == null || vid.Trim('{', '}').IndexOf(DockerGuid, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            fw.CreateFrameWindowForView(view);
                            Log.Write("shape builder: docker floated");
                            return true;
                        }
            }
            catch (Exception ex) { Log.Write("shape builder: float not available: " + ex.GetType().Name + " " + ex.Message); }
            return false;
        }

        // about 80% x 85% of CorelDRAW's window area (below its title bar, above the taskbar, on CorelDRAW's monitor),
        // centred in it; device pixels throughout (WindowFit)
        private void MakeLarge(IntPtr window)
        {
            if (!(WindowFitNative.CorelArea() is ScreenBox area))
            {
                Log.Write("shape builder: CorelDRAW's window area is not known; the docker window is left as it is");
                return;
            }
            var big = WindowFit.Centred(area, 0.8, 0.85, WindowFitNative.Px(window, 1000), WindowFitNative.Px(window, 720));
            WindowFitNative.Place(window, big, MinWidth, MinHeight, "shape builder made large");
            FloatKeeper.Want(this, big);   // fitted from this from now on (grows back with CorelDRAW)
            Log.Write("shape builder: docker window made large");
        }

        // ------------------------------------------------------------------ open large while building, small after Put in CorelDRAW

        // the floating window's place before the page asked for it large, so "small" can put it back
        private RECT? _smallRect;

        /// <summary>
        /// The page's {type:"dockMode", mode:"large"|"small"} (docs\ShapeBuilder_Bridge.md 3.13). CorelDRAW has no call for
        /// an add-on to float, dock, size or move a docker, so this only works when the docker already floats in a window
        /// of its own (owned by CorelDRAW, not one of CorelDRAW's frame windows): "large" makes that window 75% of
        /// CorelDRAW's window area (below CorelDRAW's title bar, above the taskbar), centred, and remembers where it was;
        /// "small" puts it back, fitted to CorelDRAW's window as it is now (or, if nothing is remembered, makes it a narrow
        /// column at its right edge). A docked docker, a window with no owner, or CorelDRAW's own window is never
        /// touched: there the page itself switches between its large and small views.
        /// </summary>
        private void DockMode(bool small)
        {
            try
            {
                var root = RootWindow();
                var main = ToolKit.MainWindow;
                if (root == IntPtr.Zero || main == IntPtr.Zero) return;
                if (IsCorelFrame(root, main)) return;                              // docked: never resized from here
                if (GetWindow(root, 4 /* GW_OWNER */) == IntPtr.Zero) return;      // not a floating docker window
                if (!GetWindowRect(root, out var now)) return;
                // CorelDRAW's window area (below its title bar, above the taskbar, on CorelDRAW's monitor; device
                // pixels); none while CorelDRAW is minimized: nothing is changed then
                if (!(WindowFitNative.CorelArea() is ScreenBox wa)) return;
                int aw = wa.W, ah = wa.H;
                if (aw < 200 || ah < 200) return;
                if (!small)
                {
                    int w = (int)(aw * 0.75), h = (int)(ah * 0.75);
                    if (now.Right - now.Left >= w && now.Bottom - now.Top >= h) return;   // already large: left as it is
                    _smallRect = now;
                    var large = WindowFit.Centred(wa, 0.75, 0.75, 0, 0);
                    WindowFitNative.Place(root, large, MinWidth, MinHeight, "shape builder large");
                    FloatKeeper.Want(this, large);
                    Log.Write("shape builder: docker window opened large");
                    return;
                }
                if (_smallRect is RECT s)
                {
                    _smallRect = null;
                    // the place from before, made to fit CorelDRAW's window as it is now (it may have moved or been maximized)
                    var back = new ScreenBox(s.Left, s.Top, s.Right, s.Bottom);
                    WindowFitNative.Place(root, back, MinWidth, MinHeight, "shape builder small");
                    FloatKeeper.Want(this, back);
                    Log.Write("shape builder: docker window put back to its small size");
                    return;
                }
                int sw = WindowFitNative.Px(root, 400), sh = Math.Min(ah, Math.Max(WindowFitNative.Px(root, 560), (int)(ah * 0.7)));
                if (now.Right - now.Left <= sw) return;                              // already small
                int x = Math.Min(now.Right, wa.R) - sw, y = now.Top;
                var column = ScreenBox.Of(x, y, sw, sh);
                WindowFitNative.Place(root, column, MinWidth, MinHeight, "shape builder small");
                FloatKeeper.Want(this, column);
                Log.Write("shape builder: docker window made small");
            }
            catch (Exception ex) { Log.Write("shape builder: dock mode not changed: " + ex.Message); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    }
}
