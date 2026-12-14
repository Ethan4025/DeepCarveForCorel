using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CDoc = Corel.Interop.VGCore.Document;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// The 3D Proof docker (Addon\AppUI.xslt, its own WebView2, 2026-12-07): ui\proof3d.html shows every Shape Builder stone
    /// in the drawing in 3D, stacked as they will be set. It is a viewer only: no settings. The stones are built by the
    /// unchanged Shape Builder page (ui\shapebuilder.html), loaded hidden inside the page; ui\proof3d\p3-hook.js, run in
    /// that frame before its own scripts, gives it a stand-in for the add-on so its calls go to this page, which answers
    /// them or passes the few allowed ones here (Proof3DHost "sb"). docs\Proof3D.md.
    /// The drawing is read only when the page asks (Load, Load Again), inside ToolKit.Look. Since round 14 (owner,
    /// 2026-12-08: the face pages' designs show on the 3D stone by themselves, without Load Again) the docker hears the
    /// drawing's edits while it is loaded, and some time after the last one tells the page "changed"; the page then reads
    /// the stones and loads again only when the drawing's mark changed (<see cref="Proof3DStone.DrawingMark"/>).
    /// </summary>
    public sealed class Proof3DDocker : UserControl
    {
        public const string DockerGuid = "b6559d4b-548c-41f6-8fe8-f19857860c9b";
        private const string Origin = "https://deepcarve.local/";
        private const string PageUrl = Origin + "proof3d.html";

        private static Proof3DDocker _newest;
        private static bool _pendingLoad;

        private readonly TextBlock _status;
        private WebView2 _web;
        private bool _started, _ready;
        private CoreWebView2 _core;
        private string _mappedOwn;

        public Proof3DDocker() : this(null) { }

        public Proof3DDocker(object app)
        {
            DockerUI.UseAddonFolder();
            ToolKit.Use(app);
            try { Workspace.DeepCarveMenu.Register(app); }   // the DeepCarve menu works with only this docker open
            catch (Exception ex) { Log.Write("3d proof: DeepCarve menu not registered: " + ex.Message); }
            Background = Brushes.White;
            MinWidth = 320; MinHeight = 320;
            Width = double.NaN; Height = double.NaN;
            HorizontalAlignment = HorizontalAlignment.Stretch; VerticalAlignment = VerticalAlignment.Stretch;
            _status = new TextBlock { Text = "Loading the 3D Proof", Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80)) };
            Content = _status;
            FloatKeeper.Watch(this, "3d proof");   // floating: kept inside CorelDRAW's window (never docked ones)
            CrashGuard.Watch(this);                  // crash review 2026-12-09: the safety net's note shows over this docker
            Loaded += async (s, e) =>
            {
                try
                {
                    _newest = this;
                    Listen(true);
                    if (_started) { Flush(); return; }
                    await StartAsync();
                }
                catch (Exception ex) { CrashGuard.Caught("3d proof: opening the docker", ex, this); }
            };
            Unloaded += (s, e) => Listen(false);
        }

        // ------------------------------------------------------------------ the drawing's edits (round 14)

        /// <summary>How long after the last edit the page is told (DrawingWatch, shared with the Shape Builder since 2026-12-08).</summary>
        internal const int ChangeMs = DrawingWatch.ChangeMs;

        // the drawing's edits: heard while the docker is on screen, "changed" told to the page (DrawingWatch, owner 2026-12-08:
        // the same watcher now also tells the Shape Builder's own 3D view)
        private DrawingWatch _watch;

        /// <summary>Whether the page is told "changed" now (pure; Proof3DSelfTest): <see cref="DrawingWatch.ChangeReady"/>.</summary>
        internal static SbLinks.Live ChangeReady(bool busy, bool exporting, bool quiet, bool mouseDown, bool editingText, bool eventsOn, bool inFront, bool textTool)
            => DrawingWatch.ChangeReady(busy, exporting, quiet, mouseDown, editingText, eventsOn, inFront, textTool);

        private void Listen(bool on)
        {
            if (_watch == null)
                _watch = new DrawingWatch(Dispatcher, () => _ready && _web?.CoreWebView2 != null,
                    () => Post(new { type = "event", panel = "p3", name = "changed", payload = new { } }), "3d proof");
            _watch.Listen(on);
        }

        /// <summary>Whether the owner is at work in this drawing right now (<see cref="DrawingWatch.OwnerAtWork"/>).</summary>
        internal static bool OwnerAtWork(CDoc d) => DrawingWatch.OwnerAtWork(d);

        /// <summary>Opens the 3D Proof docker. load: the page reads the drawing's stones again (DeepCarve &gt; 3D Proof).</summary>
        public static void Show(bool load)
        {
            if (load) _pendingLoad = true;
            try { ToolKit.App?.FrameWork.ShowDocker(DockerGuid); }
            catch (Exception ex) { Log.Write("3d proof: docker not shown: " + ex.Message); }
            _newest?.Flush();
        }

        // a load asked for from the menu while the page is already open: the page reads the drawing again. Only the docker
        // on screen takes it: a closed one (or one CorelDRAW replaced with a new docker, whose page then gets it in hello as
        // fromMenu) leaves it waiting; when the same docker is shown again its Loaded calls this
        private void Flush()
        {
            if (!_ready || !_pendingLoad || !IsLoaded || _newest != this || _web?.CoreWebView2 == null) return;
            _pendingLoad = false;
            Post(new { type = "event", panel = "p3", name = "load", payload = new { } });
        }

        private async Task StartAsync()
        {
            if (_started) return;
            _started = true;
            try
            {
                var folder = DockerUI.Folder;
                WebHost.EnsureLoader(folder);
                var userData = WebHost.UserData();
                _web = new WebView2();
                Content = _web;
                var env = await WebHost.CreateAsync(userData);
                await _web.EnsureCoreWebView2Async(env);
                var core = _web.CoreWebView2;
                CrashGuard.WatchWeb(core, "3d proof");
                core.Settings.AreDefaultContextMenusEnabled = false;
                var ui = Path.Combine(folder, "ui");
                core.SetVirtualHostNameToFolderMapping("deepcarve.local", ui, CoreWebView2HostResourceAccessKind.Allow);
                WebHost.MapOwnFolder(core, ref _mappedOwn);
                FillRoots();
                core.AddWebResourceRequestedFilter(SbGranites.FillsPrefix + "*", CoreWebView2WebResourceContext.All);
                core.AddWebResourceRequestedFilter(Proof3DArt.UrlPrefix + "*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += (s, e) =>
                {
                    string uri = null;
                    try { uri = e.Request.Uri; } catch { }
                    if (uri != null && uri.StartsWith(Proof3DArt.UrlPrefix, StringComparison.OrdinalIgnoreCase)) Proof3DArt.Respond(e, env, uri);
                    else ServeFill(e, env);
                };
                try { Proof3DArt.Clean(); } catch (Exception ex) { Log.Write("3d proof: old face pictures not cleaned: " + ex.Message); }
                core.NavigationStarting += (s, e) =>
                {
                    if (!e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
                };
                // the hidden Shape Builder engine frame (and nothing else) may load inside the page
                core.FrameNavigationStarting += (s, e) =>
                {
                    if (!e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase) && !string.Equals(e.Uri, "about:blank", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
                };
                core.NewWindowRequested += (s, e) => { e.Handled = true; };
                core.WebMessageReceived += (s, e) =>
                {
                    // only the 3D Proof page itself talks to the add-on (never the engine frame or anything else)
                    string source = null, text = null;
                    try { source = e.Source; } catch { }
                    if (source == null || !source.StartsWith(PageUrl, StringComparison.OrdinalIgnoreCase)) return;
                    try { text = e.TryGetWebMessageAsString(); } catch { }
                    if (text != null) Dispatcher.BeginInvoke(new Action(() => Handle(text)));
                };
                // the engine hook runs in every document of THIS browser before its own scripts; it acts only in the
                // Shape Builder frame inside proof3d.html (it checks both addresses) and does nothing anywhere else
                var hook = File.ReadAllText(Path.Combine(ui, "proof3d", "p3-hook.js"));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(hook);
                _core = core;
                core.Navigate(PageUrl);
                Log.Write("3d proof docker started");
            }
            catch (Exception ex)
            {
                Log.Write("3d proof docker failed: " + ex);
                _status.Text = "The 3D Proof could not start.\n\n" + ex.Message + "\n\nDetails: " + Log.FilePath;
                Content = _status;
            }
        }

        // ------------------------------------------------------------------ the granite pictures (as the Shape Builder docker serves them)

        private const long MaxFillBytes = 64L * 1024 * 1024;
        private volatile string _fillOwn, _fillTextures, _fillSteeled, _fillMade;

        private void FillRoots()
        {
            try { _fillOwn = FillsLibrary.OwnRoot; } catch { _fillOwn = null; }
            try { _fillTextures = SbGranites.TexturesFolder; } catch { _fillTextures = null; }
            // owner, 2026-12-10: the Steeled pictures DeepCarve makes (FillsSteeled), served by their exact name only
            try { _fillSteeled = FillsSteeled.Root; } catch { _fillSteeled = null; }
            // owner, 2026-12-12: the Sawn and Rock Pitch pictures DeepCarve makes (FillsMade), by their exact names only
            try { _fillMade = FillsMade.Root; } catch { _fillMade = null; }
        }

        /// <summary>https://dcart.local/fills/... : one granite library picture, read only (copied from ShapeBuilderDocker.ServeFill).</summary>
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
            catch (Exception ex) { Log.Write("3d proof: granite picture not served: " + ex.Message); return; }
            // the read runs in the background, the answer is made back on CorelDRAW's thread (owner's log 2026-12-09:
            // "CoreWebView2 members can only be accessed from the UI thread", WebServe)
            string own = _fillOwn, textures = _fillTextures, steeled = _fillSteeled, made = _fillMade;
            WebServe.Deferred(Dispatcher, e, env, () => WebServe.ReadAll(SbGranites.FillFile(uri, own, textures, steeled, made), MaxFillBytes),
                SbGranites.FillHeaders, Proof3D.Proof3DArt.AllowPage, () => _web != null && _core != null, "3d proof: granite picture");
        }

        // ------------------------------------------------------------------ the page's messages

        // crash review 2026-12-09 (0.1.5): the page's message runs whole inside one catch, so no error in it can end CorelDRAW
        private async void Handle(string text)
        {
            try { await HandleAsync(text); }
            catch (Exception ex) { CrashGuard.Caught("3d proof: a page message", ex, this); }
        }

        // {type:"call", id, panel:"p3", action, args} -> {type:"reply", id, ok, result | error, stop}
        private async Task HandleAsync(string text)
        {
            JObject msg;
            try { msg = JObject.Parse(text); } catch { return; }
            switch (msg["type"]?.Type == JTokenType.String ? (string)msg["type"] : null)
            {
                case "ready":
                    // the page reads the drawing by itself when it opens; hello tells it whether the opening was the
                    // user's DeepCarve > 3D Proof click (then the face designs are read too: they are made only on a click)
                    _ready = true;
                    return;
                case "signIn":
                    SubscriptionLock.SignIn();
                    return;
                case "openHelp":
                    ToolsDocker.Show("help/3d-proof");
                    return;
                case "call":
                    break;
                default:
                    return;
            }
            string Text(string key) => msg[key]?.Type == JTokenType.String ? (string)msg[key] : null;
            var id = Text("id");
            var panel = Text("panel");
            var action = Text("action") ?? "";
            var args = msg["args"] as JObject ?? new JObject();
            if (panel != "p3") { Post(new { type = "reply", id, ok = false, error = Proof3DHost.OnlyShows, stop = true }); return; }
            // the same subscription lock as the Shape Builder: only hello is answered when locked (it says locked: true)
            if (action != "hello" && !SubscriptionLock.Open(out var why))
            {
                Post(new { type = "reply", id, ok = false, error = why, stop = true, locked = true });
                return;
            }
            // crash review 2026-12-09 (0.1.5): the last action is kept (CrashGuard: one log line, last-action-<pid>.txt)
            var trail = CrashGuard.Begin("3d proof", action);
            try
            {
                if (action == "readStone")
                {
                    // the folders may have changed in Settings since the docker opened (no events are heard)
                    FillRoots();
                    try { if (_core != null) WebHost.MapOwnFolder(_core, ref _mappedOwn); } catch { }
                }
                // crash review 2026-12-09: the face pictures are made only once CorelDRAW is idle (every message before
                // them handled), never inside another dispatch; Proof3DHost.FaceArt then checks Proof3DSteps.RunGate
                if (action == "faceArt" || action == "faceArtPicture") await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                // Save Picture waits for the upload to DeepCarve (the docker stays free meanwhile)
                var result = Proof3DHost.IsAsync(action) ? await Proof3DHost.CallAsync(action, args) : Proof3DHost.Call(action, args);
                if (action == "hello")
                {
                    var jo = JObject.FromObject(result);
                    jo["fromMenu"] = _pendingLoad;
                    _pendingLoad = false;
                    result = jo;
                }
                Post(new { type = "reply", id, ok = true, result });
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                if (!(inner is ToolStop)) Log.Write("3d proof: " + action + " failed: " + inner);
                Post(new { type = "reply", id, ok = false, error = inner is ToolStop ? inner.Message : "This did not work (details in the log). Try again.", stop = inner is ToolStop });
            }
            finally { trail?.Dispose(); }
        }

        private void Post(object o)
        {
            try
            {
                var json = JsonConvert.SerializeObject(o);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { _web?.CoreWebView2?.PostWebMessageAsString(json); }
                    catch (Exception ex) { Log.Write("3d proof: post failed: " + ex.Message); }
                }));
            }
            catch (Exception ex) { Log.Write("3d proof: message not made for the page: " + ex.Message); }
        }
    }
}
