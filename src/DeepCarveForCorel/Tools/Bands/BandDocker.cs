using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Band docker (docs\BandBuilder-Plan.md, B5 step 6; 2026-12-14): a modeless window beside the drawing (Addon\AppUI.xslt,
    /// its own WebView2, as the Pricing and 3D Proof dockers) showing ui\band\band.html. It stays open while the designer
    /// draws (plan part A: "The Band window opens beside the drawing and stays open while you work"). The page's calls go to
    /// <see cref="BandWindow"/>; the selection and the drawing's edits (DrawingWatch, debounced) are passed on so the
    /// window follows the stone picked and redraws its preview while the section is drawn.
    /// </summary>
    public sealed class BandDocker : UserControl
    {
        public const string DockerGuid = "28b423e4-1243-4827-b3c3-c7cc140fbb78";
        private const string Origin = "https://deepcarve.local/";
        private const string PageUrl = Origin + "band/band.html";

        private static BandDocker _newest;

        private readonly TextBlock _status;
        private WebView2 _web;
        private bool _started, _ready, _hooked;
        private DrawingWatch _watch;
        private DispatcherTimer _selectionTimer;

        public BandDocker() : this(null) { }

        public BandDocker(object app)
        {
            DockerUI.UseAddonFolder();
            ToolKit.Use(app);
            try { Workspace.DeepCarveMenu.Register(app); }   // the DeepCarve menu works with only this docker open
            catch (Exception ex) { Log.Write("band window: DeepCarve menu not registered: " + ex.Message); }
            Background = Brushes.White;
            MinWidth = 300; MinHeight = 320;
            Width = double.NaN; Height = double.NaN;
            HorizontalAlignment = HorizontalAlignment.Stretch; VerticalAlignment = VerticalAlignment.Stretch;
            _status = new TextBlock { Text = "Loading the Band window", Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80)) };
            Content = _status;
            FloatKeeper.Watch(this, "band window");   // floating: kept inside CorelDRAW's window (never docked ones)
            CrashGuard.Watch(this);
            Loaded += async (s, e) =>
            {
                try
                {
                    _newest = this;
                    Hook(true);
                    if (_started) { SelectionSoon(); return; }
                    await StartAsync();
                }
                catch (Exception ex) { CrashGuard.Caught("band window: opening the docker", ex, this); }
            };
            Unloaded += (s, e) => Hook(false);
        }

        /// <summary>Opens the Band docker (the Band button); the page looks at the selection again.</summary>
        public static void Show()
        {
            try { ToolKit.App?.FrameWork.ShowDocker(DockerGuid); }
            catch (Exception ex) { Log.Write("band window: docker not shown: " + ex.Message); }
            _newest?.SelectionSoon();
        }

        // ------------------------------------------------------------------ the selection and the drawing's edits

        private void Hook(bool on)
        {
            if (on == _hooked) return;
            _hooked = on;
            if (_watch == null)
                _watch = new DrawingWatch(Dispatcher, () => _ready && _web?.CoreWebView2 != null, OnDrawingChanged, "band window");
            try { _watch.Listen(on); } catch (Exception ex) { Log.Write("band window: drawing edits not followed: " + ex.Message); }
            if (on) DocumentEvents.SelectionChanged += OnSelection;
            else DocumentEvents.SelectionChanged -= OnSelection;
        }

        private void OnSelection() => SelectionSoon();

        // a click in the drawing raises several selection events: the page is told once, a little later
        private void SelectionSoon()
        {
            if (!_ready) return;
            if (_selectionTimer == null)
            {
                _selectionTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (s, e) =>
                {
                    _selectionTimer.Stop();
                    Post(new { type = "event", panel = "bd", name = "selection", payload = new { } });
                }, Dispatcher);
            }
            _selectionTimer.Stop();
            _selectionTimer.Start();
        }

        // the drawing changed (the section being drawn, the stone resized): a new preview only when it looks different
        private void OnDrawingChanged()
        {
            try
            {
                var p = BandWindow.Changed();
                if (p != null) Post(new { type = "event", panel = "bd", name = "preview", payload = p });
            }
            catch (Exception ex) { Log.Write("band window: the preview was not made again: " + ex.Message); }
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
                var userData = WebHost.UserData();
                _web = new WebView2();
                Content = _web;
                var env = await WebHost.CreateAsync(userData);
                await _web.EnsureCoreWebView2Async(env);
                var core = _web.CoreWebView2;
                CrashGuard.WatchWeb(core, "band window");
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.SetVirtualHostNameToFolderMapping("deepcarve.local", Path.Combine(folder, "ui"), CoreWebView2HostResourceAccessKind.Allow);
                core.NavigationStarting += (s, e) =>
                {
                    if (!e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
                };
                core.FrameNavigationStarting += (s, e) => { e.Cancel = true; };
                core.NewWindowRequested += (s, e) => { e.Handled = true; };
                core.WebMessageReceived += (s, e) =>
                {
                    // only the Band page itself talks to the add-on
                    string source = null, text = null;
                    try { source = e.Source; } catch { }
                    if (source == null || !source.StartsWith(PageUrl, StringComparison.OrdinalIgnoreCase)) return;
                    try { text = e.TryGetWebMessageAsString(); } catch { }
                    if (text != null) Dispatcher.BeginInvoke(new Action(() => Handle(text)));
                };
                core.Navigate(PageUrl);
                Log.Write("band window docker started");
            }
            catch (Exception ex)
            {
                Log.Write("band window docker failed: " + ex);
                _status.Text = "The Band window could not start.\n\n" + ex.Message + "\n\nDetails: " + Log.FilePath;
                Content = _status;
            }
        }

        // crash review 2026-12-09 (0.1.5): the page's message runs whole inside one catch, so no error in it can end CorelDRAW
        private void Handle(string text)
        {
            try { HandleMessage(text); }
            catch (Exception ex) { CrashGuard.Caught("band window: a page message", ex, this); }
        }

        // {type:"call", id, panel:"bd", action, args} -> {type:"reply", id, ok, result | error, stop}
        private void HandleMessage(string text)
        {
            JObject msg;
            try { msg = JObject.Parse(text); } catch { return; }
            switch (msg["type"]?.Type == JTokenType.String ? (string)msg["type"] : null)
            {
                case "ready": _ready = true; return;
                case "signIn": SubscriptionLock.SignIn(); return;
                case "openHelp": ToolsDocker.Show("help/stone-pieces"); return;
                case "call": break;
                default: return;
            }
            string Text(string key) => msg[key]?.Type == JTokenType.String ? (string)msg[key] : null;
            var id = Text("id");
            var action = Text("action") ?? "";
            var args = msg["args"] as JObject ?? new JObject();
            if (Text("panel") != "bd") { Post(new { type = "reply", id, ok = false, error = "This page cannot ask that.", stop = true }); return; }
            // the same subscription lock as the other dockers: only hello is answered when locked
            if (action != "hello" && !SubscriptionLock.Open(out var why))
            {
                Post(new { type = "reply", id, ok = false, error = why, stop = true, locked = true });
                return;
            }
            var trail = CrashGuard.Begin("band window", action);
            try
            {
                var result = BandWindow.Call(action, args);
                Post(new { type = "reply", id, ok = true, result });
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                if (!(inner is ToolStop)) Log.Write("band window: " + action + " failed: " + inner);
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
                    catch (Exception ex) { Log.Write("band window: post failed: " + ex.Message); }
                }));
            }
            catch (Exception ex) { Log.Write("band window: message not made for the page: " + ex.Message); }
        }
    }
}
