using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeepCarve.Corel.Connection;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The DeepCarve Orders docker. CorelDRAW instantiates this type through a "wpfhost" item
    /// (Addon\AppUI.xslt: hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.DockerUI")
    /// and passes the running CorelDRAW Application to the constructor.
    /// The control hosts a WebView2 that shows the DeepCarve design-system UI (ui\index.html).
    /// </summary>
    public sealed class DockerUI : UserControl
    {
        private static readonly string AddonDir =
            Path.GetDirectoryName(new Uri(typeof(DockerUI).Assembly.CodeBase).LocalPath);

        private readonly object _corelApp;          // Corel.Interop.VGCore.Application
        private readonly TextBlock _status;
        private WebView2 _web;
        private WebBridge _bridge;
        private bool _started;
        private static EventHandler<bool> _connectionHandler;   // the newest docker's; replaced when another docker starts
        private static Action<AddonSettings> _autosaveHandler;  // the same: follows a shop setup loaded in the Settings docker
        private static IDisposable _artboardWatch;               // the same: the newest docker's artboard watch (CorelDRAW's events)
        private static Action<string> _timerPost;                // the same: the newest docker's page gets the time tracker's updates

        static DockerUI()
        {
            // CorelDRAW's base directory is Programs64, not our add-on folder: resolve our
            // dependencies (WebView2, Newtonsoft) from beside DeepCarve.dll.
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                var file = Path.Combine(AddonDir, new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
        }

        /// <summary>Makes sure the add-on's own libraries are found (the static constructor above does it).</summary>
        internal static void UseAddonFolder() { }

        internal static string Folder { get { return AddonDir; } }

        public DockerUI() : this(null) { }

        public DockerUI(object app)
        {
            _corelApp = app;
            Log.Write("DockerUI created (app " + (app == null ? "null" : "provided") + ")");

            Background = Brushes.White;
            // Resizable inside CorelDRAW: no fixed size, so the docker can be dragged wider without
            // limit; MinWidth is the floor the layout is designed for (matches body min-width in app.css).
            MinWidth = 280;
            MinHeight = 320;
            Width = double.NaN;
            Height = double.NaN;
            HorizontalAlignment = HorizontalAlignment.Stretch;
            VerticalAlignment = VerticalAlignment.Stretch;
            _status = new TextBlock
            {
                Text = "Loading DeepCarve…",
                Margin = new Thickness(16),
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80))
            };
            Content = _status;
            FloatKeeper.Watch(this, "orders");   // floating: kept inside CorelDRAW's window (never docked ones)
            Tools.CrashGuard.Watch(this);   // crash review 2026-12-09: the safety net's note shows over this docker
            Loaded += async (s, e) =>
            {
                try
                {
                    // shown again after it was closed: a toolbar click that reopened it is waiting
                    if (_started) { Workspace.DeepCarveCommands.Shown(PostToPage); return; }
                    await StartAsync();
                }
                catch (Exception ex) { Tools.CrashGuard.Caught("orders: opening the docker", ex, this); }
            };
        }

        private async Task StartAsync()
        {
            if (_started) return;
            _started = true;
            try
            {
                AddonRuntime.EnsureStarted();   // connect-on-launch + hourly heartbeat
                // the Settings page changes the design tools' presets and granite options: they need CorelDRAW too
                try { Tools.ToolKit.Use(_corelApp); } catch (Exception ex) { Log.Write("tools not started from the docker: " + ex.Message); }

                // Preload the native loader from our folder so WebView2 finds it.
                WebHost.EnsureLoader(AddonDir);

                // WebView2 user data (keeps the DeepCarve sign-in between runs).
                var userData = WebHost.UserData();

                _web = new WebView2();
                Content = _web;

                var env = await WebHost.CreateAsync(userData);
                await _web.EnsureCoreWebView2Async(env);
                Tools.CrashGuard.WatchWeb(_web.CoreWebView2, "orders");

                // The DeepCarve sign-in lives in this browser's data folder: reading it starts now.
                AddonRuntime.Session.Attach(_web.CoreWebView2, env, OwnerWindow);

                // Printing uses the Windows print dialog (its own window): the browser's print preview would be
                // drawn inside the narrow docker.
                var artboards = new Artboards.ArtboardService(_corelApp);
                // The docker follows the artboard: switching to another order's document shows that order.
                // An earlier docker's watch is stopped (its page is gone; CorelDRAW's events no longer keep it alive).
                try { _artboardWatch?.Dispose(); } catch (Exception ex) { Log.Write("older artboard watch not stopped: " + ex.Message); }
                _artboardWatch = artboards.Watch(id => PostToPage(Newtonsoft.Json.JsonConvert.SerializeObject(
                    new { type = "artboard", payload = new { orderId = id } })),
                    a => Dispatcher.BeginInvoke(a, System.Windows.Threading.DispatcherPriority.Background));
                var settings = AddonSettings.Current;
                artboards.ConfigureAutosave(settings.Autosave, settings.AutosaveMinutes,
                    (id, at) => PostToPage(Newtonsoft.Json.JsonConvert.SerializeObject(
                        new { type = "autosaved", payload = new { orderId = id, at } })));
                // A shop setup loaded in the Settings docker changes the running autosave timer at once.
                if (_autosaveHandler != null) AddonSettings.Changed -= _autosaveHandler;
                _autosaveHandler = s => Dispatcher.BeginInvoke(new Action(() => artboards.ConfigureAutosave(s.Autosave, s.AutosaveMinutes, null)));
                AddonSettings.Changed += _autosaveHandler;
                _bridge = new WebBridge(AddonRuntime.Client, new Proofs.ProofService(_corelApp), artboards, settings, PostToPage,
                    () => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { _web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.System); }
                        catch (Exception ex) { Log.Write("print error: " + ex.Message); }
                    })));
                _bridge.DragSource = this;       // saved files dragged out of the page start their Windows drag here
                // The design time tracker runs from the start (it counts once work is done on an order's drawing),
                // and sends its { type: "timer" } updates to this page.
                // An earlier docker's page no longer gets them.
                if (_timerPost != null) Orders.OrderTimer.Detach(_timerPost);
                _timerPost = PostToPage;
                try { Orders.OrderTimer.Start(_corelApp, _timerPost); }
                catch (Exception ex) { Log.Write("time tracker not started: " + ex.Message); }
                // The DeepCarve toolbar of CorelDRAW sends its clicks to this (the newest) docker.
                Workspace.DeepCarveCommands.Attach(_corelApp, artboards, PostToPage,
                    a => Dispatcher.BeginInvoke(a, System.Windows.Threading.DispatcherPriority.Background),
                    () => IsLoaded && _web != null && _web.CoreWebView2 != null);
                _web.CoreWebView2.WebMessageReceived += async (s, e) =>
                {
                    try
                    {
                        var text = e.TryGetWebMessageAsString();
                        // A picture dropped on the page arrives beside the message: only the host can read its path.
                        string dropped = null;
                        try
                        {
                            var extra = e.AdditionalObjects;
                            if (extra != null)
                                foreach (var o in extra)
                                    if (o is CoreWebView2File f) { dropped = f.Path; break; }
                        }
                        catch (Exception ex) { Log.Write("dropped file unreadable: " + ex.Message); }
                        await WebBridge.OnUiContext(Dispatcher, () => _bridge.HandleMessageAsync(text, dropped));
                    }
                    catch (Exception ex) { Log.Write("bridge error: " + ex); }
                };
                // signed in or out of DeepCarve: the page shows it and loads the orders again
                // (only the newest docker listens: an earlier one is not kept alive by this process-wide event)
                if (_connectionHandler != null) AddonRuntime.Connection.ConnectionChanged -= _connectionHandler;
                // the company sync reads/writes the settings on this (UI) thread, which owns them
                // Update: the admin prompt is asked for on this (UI) thread, with CorelDRAW in front (owner, 2026-12-12)
                Updates.UpdateService.RunOnUi = a => Dispatcher.Invoke(a);
                Policy.CompanyConfigHook.RunOnUi = a => { try { Dispatcher.Invoke(a); } catch (Exception ex) { Log.Write("company sync: ui run failed: " + ex.Message); } };
                _connectionHandler = (s, connected) =>
                {
                    PostToPage(WebBridge.ConnectionEvent(AddonRuntime.Client));
                    // signed in: compare this PC's settings to the company's shared copy and offer to sync if they differ
                    if (connected) Policy.CompanyConfigHook.OnSignedIn(PostToPage);
                };
                AddonRuntime.Connection.ConnectionChanged += _connectionHandler;

                // Serve ui\ as a virtual https origin (secure context for the session-bridge).
                _web.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "deepcarve.local", Path.Combine(AddonDir, "ui"),
                    CoreWebView2HostResourceAccessKind.Allow);
                // only our own pages: links elsewhere are not followed, and no other windows open
                _web.CoreWebView2.NavigationStarting += (s, e) =>
                {
                    if (!e.Uri.StartsWith("https://deepcarve.local/", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
                };
                _web.CoreWebView2.NewWindowRequested += (s, e) => { e.Handled = true; };
#if !DEBUG
                _web.CoreWebView2.Settings.AreDevToolsEnabled = false;
                _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
#endif
                _web.CoreWebView2.Navigate("https://deepcarve.local/index.html");
                Log.Write("WebView2 started, runtime " + env.BrowserVersionString);
                // crash review 2026-12-09: a 3D picture step CorelDRAW did not survive last time is logged and turned off on this PC
                try { DeepCarve.Corel.Proof3D.Proof3DSteps.CheckLastRun(); } catch (Exception ex) { Log.Write("3d proof: last run not checked: " + ex.Message); }
            }
            catch (Exception ex)
            {
                Log.Write("startup failed: " + ex);
                _status.Text = "DeepCarve could not start.\n\n" + ex.Message +
                               "\n\nDetails: " + Log.FilePath;
                Content = _status;
            }
        }

        /// <summary>The CorelDRAW window this docker is in: the sign-in window opens over it.</summary>
        private IntPtr OwnerWindow() => WebHost.RootWindow(this);

        private void PostToPage(string json)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { _web?.CoreWebView2?.PostWebMessageAsString(json); }
                catch (Exception ex) { Log.Write("post error: " + ex.Message); }
            }));
        }
    }
}
