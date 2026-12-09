using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeepCarve.Corel.Tools;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The DeepCarve window's page: shows ui\window\window.html in the floating window titled "DeepCarve"
    /// (<see cref="WindowFloat"/>; see docs\DeepCarveWindow_Integration_Todo.md). What it shows follows the selection
    /// (WindowWatch, WindowRead); its changes go through WindowBridge and WindowPanel, one Undo step each.
    /// The user always sees it as "DeepCarve" (help: "the DeepCarve window"), never by any other name.
    /// Until 2026-12-07 this control was hosted in a CorelDRAW docker; the owner asked for a window that only floats, so
    /// it now lives in its own floating window (the class keeps its name so its callers did not change). One control per
    /// window; if a newer one is ever made, the newest one gets the refreshes and older ones unhook on Unloaded.
    /// </summary>
    public sealed class WindowDocker : UserControl
    {
        /// <summary>The docker the window was until 2026-12-07. No longer declared in AppUI.xslt; only
        /// tools\make-workspace.ps1 (step 2h) and Addon\*.xslt still name it, to take it out of existing workspaces.</summary>
        public const string OldDockerGuid = "0d2ce4a1-6397-4478-ae11-28ffb30b99b1";
        /// <summary>The checkButton that shows/hides the window (Window &gt; Dockers; bound to DeepCarveMenuDS.Window).</summary>
        public const string CheckButtonGuid = "dde56d14-1179-499c-aaa8-72564f297c9c";
        /// <summary>The DeepCarve Orders docker (DeepCarveCommands.DockerGuid, renamed from "DeepCarve").</summary>
        public const string OrdersDockerGuid = "e6ab395f-e56f-403b-a33b-770406ce73fb";

        private const string PageUrl = "https://deepcarve.local/window/window.html";

        private static WindowDocker _newest;

        /// <summary>Shown or hidden (Loaded, Unloaded, IsVisibleChanged): the toolbar toggle follows it.</summary>
        public static event Action VisibleChanged;

        private readonly TextBlock _status;
        private WebView2 _web;
        private bool _started, _ready, _hooked, _toolBusy;
        private string _mappedOwn;

        // the views posted (stale guard), the page's open tab per view, and what was posted last (dedupe)
        internal readonly WindowSeqBook Book = new WindowSeqBook();
        private readonly Dictionary<string, string> _tabs = new Dictionary<string, string>();
        private long _seq;
        private string _lastView, _lastPatch;
        private string _kind = WindowKinds.NoDoc;
        private WindowSelection _readSel;   // the last refresh's read, for its slow checks
        private long _readSeq;

        // the page's busy note has two sources: a tool waiting for clicks on the drawing (its instruction wins) and any
        // DeepCarve tool working; both go through PostBusy, so neither overwrites the other
        private string _clickWhy, _postedBusy;
        internal const string ToolWorkingWords = "A DeepCarve tool is working";

        /// <summary>Test hook (WindowLiveTest): when set, messages for the page go here instead.</summary>
        internal Action<string> Spy;

        /// <summary>A window call is being handled (no refresh meanwhile).</summary>
        internal bool Busy { get; set; }

        /// <summary>A change from the window is running (WindowBridge refuses a second one until it is done).</summary>
        internal bool CallRunning { get; set; }

        /// <summary>The page said it has the keyboard ({type:"focus", on}); WPF often does not see it inside WebView2.</summary>
        internal bool PageHasKeyboard { get; set; }

        /// <summary>The window has the keyboard: it refreshes even with the Text tool in hand (WindowWatch).</summary>
        internal bool HasKeyboard => PageHasKeyboard || IsKeyboardFocusWithin;

        public WindowDocker() : this(null) { }

        public WindowDocker(object app)
        {
            DockerUI.UseAddonFolder();
            ToolKit.Use(app);
            try { Workspace.DeepCarveMenu.Register(app); }   // the DeepCarve menu works with only this docker open
            catch (Exception ex) { Log.Write("window: DeepCarve menu not registered: " + ex.Message); }
            Background = Brushes.White;
            MinWidth = 280; MinHeight = 240;
            Width = double.NaN; Height = double.NaN;
            HorizontalAlignment = HorizontalAlignment.Stretch; VerticalAlignment = VerticalAlignment.Stretch;
            _status = new TextBlock { Text = "Loading DeepCarve…", Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80)) };
            Content = _status;
            CrashGuard.Watch(this);   // crash review 2026-12-09: the safety net's note shows over this window
            Loaded += async (s, e) =>
            {
                try
                {
                    var older = _newest;
                    _newest = this;
                    // an older control CorelDRAW left (unloaded before this one came): its browser is let go
                    if (older != null && older != this && !older.IsLoaded) older.DisposeWeb();
                    WindowWatch.Target = () => _newest;
                    WindowWatch.Start(Dispatcher);
                    Hook();
                    RaiseVisible();
                    if (_started) { WindowWatch.Shown(); return; }
                    await StartAsync();
                }
                catch (Exception ex) { CrashGuard.Caught("window: opening it", ex, this); }
            };
            Unloaded += (s, e) =>
            {
                Unhook();
                // no longer the newest: a new control was made, so this one's browser is let go (the newest keeps its
                // browser while its window is only hidden)
                if (_newest != this) DisposeWeb();
                RaiseVisible();
            };
            // shown again (after being hidden): what it missed comes now. Not forced: this also runs when CorelDRAW is
            // restored after a minimize, so names being typed wait as usual (WindowFloat.Open forces it when the user opens it)
            IsVisibleChanged += (s, e) => { if (IsVisible) WindowWatch.ShownAgain(); RaiseVisible(); };
        }

        /// <summary>Its window was closed for good (CorelDRAW is closing): unhooked and its browser let go.</summary>
        internal void LetGo()
        {
            Unhook();
            if (_newest == this) _newest = null;
            DisposeWeb();
        }

        /// <summary>
        /// Lets go of this control's WebView2 (a control CorelDRAW no longer uses). _started is cleared, so if CorelDRAW
        /// ever loads this control again it starts a new browser and keeps working.
        /// </summary>
        private void DisposeWeb()
        {
            var web = _web;
            if (web == null) return;
            _web = null;
            _ready = false;
            _started = false;
            _mappedOwn = null;
            _postedBusy = null;
            PageHasKeyboard = false;
            try { _status.Text = "Loading DeepCarve…"; Content = _status; } catch { }
            try { web.Dispose(); Log.Write("window: an older window's browser was let go"); }
            catch (Exception ex) { Log.Write("window: older browser not let go: " + ex.Message); }
        }

        // ------------------------------------------------------------------ showing and hiding (the toolbar toggle)

        /// <summary>Shows the floating DeepCarve window (WindowFloat; it never docks).</summary>
        public static void Show() => WindowFloat.Open(byUser: true);

        public static void Hide() => WindowFloat.Close(byUser: true);

        public static void Toggle() { if (IsShown()) Hide(); else Show(); }

        /// <summary>True while the floating DeepCarve window is open (no CorelDRAW call: cheap enough for a timer).</summary>
        public static bool IsShown() => WindowFloat.Shown;

        internal static void RaiseVisible()
        {
            var ev = VisibleChanged;
            if (ev == null || WindowFloat.Ended) return;   // CorelDRAW is closing: nobody is told
            foreach (var h in ev.GetInvocationList())
            {
                try { ((Action)h)(); } catch (Exception ex) { Log.Write("window: toggle not told: " + ex.Message); }
            }
        }

        /// <summary>The newest window is on screen (a hidden one gets no refresh; it catches up when shown).</summary>
        internal bool ShownNow => IsLoaded && IsVisible;

        // ------------------------------------------------------------------ news from CorelDRAW and the add-on

        private void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            SubscriptionLock.Changed += OnSubscription;
            ToolPaths.FoldersChanged += OnFolders;
            Updates.UpdateService.StateChanged += OnUpdate;   // the update note (owner, 2026-12-09)
        }

        private void Unhook()
        {
            if (!_hooked) return;
            _hooked = false;
            SubscriptionLock.Changed -= OnSubscription;
            ToolPaths.FoldersChanged -= OnFolders;
            Updates.UpdateService.StateChanged -= OnUpdate;
        }

        /// <summary>The update note changed (from a background thread): posted on CorelDRAW's thread by Post.</summary>
        private void OnUpdate(Updates.UpdateState s)
        {
            if (_newest != this || !_ready) return;
            Post(UpdateMessage(s));
        }

        /// <summary>{type:"update", state, version, notes, message, percent} (owner, 2026-12-09).</summary>
        internal static JObject UpdateMessage(Updates.UpdateState s)
        {
            s = s ?? new Updates.UpdateState();
            return new JObject
            {
                ["type"] = "update", ["state"] = s.State ?? "none", ["version"] = s.Version ?? "", ["notes"] = s.Notes ?? "",
                ["message"] = s.Message ?? "", ["percent"] = s.Percent
            };
        }

        private void OnSubscription()
        {
            if (_newest != this || !_ready) return;
            Post(Subscription());
        }

        private void OnFolders(string key)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { var c = _web?.CoreWebView2; if (c != null) MapLibraries(c); }
                catch (Exception ex) { Log.Write("window: library folders not mapped again: " + ex.Message); }
                if (_ready) Post(new { type = "listsChanged" });
            }));
        }

        internal static object Subscription()
        {
            bool open = SubscriptionLock.Open(out var why);
            return new { type = "subscription", locked = !open, message = open ? "" : why };
        }

        // ------------------------------------------------------------------ the page

        /// <summary>dclib.local = the DeepCarve folder (granite thumbnails). Mapped again when the folder setting changes.</summary>
        private void MapLibraries(CoreWebView2 core)
        {
            WebHost.MapOwnFolder(core, ref _mappedOwn);
        }

        private async Task StartAsync()
        {
            if (_started) return;
            _started = true;
            var startedAt = DateTime.UtcNow;
            WebView2 web = null;
            try
            {
                var folder = DockerUI.Folder;
                WebHost.EnsureLoader(folder);
                // the same browser data folder as the other DeepCarve dockers
                var userData = WebHost.UserData();

                web = _web = new WebView2();
                Content = _web;
                var env = await WebHost.CreateAsync(userData);
                if (_web != web) return;   // let go meanwhile (DisposeWeb)
                await web.EnsureCoreWebView2Async(env);
                if (_web != web) return;
                var core = web.CoreWebView2;
                CrashGuard.WatchWeb(core, "window");
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.SetVirtualHostNameToFolderMapping("deepcarve.local", Path.Combine(folder, "ui"), CoreWebView2HostResourceAccessKind.Allow);
                MapLibraries(core);
                // only our own pages
                core.NavigationStarting += (s, e) =>
                {
                    if (!e.Uri.StartsWith("https://deepcarve.local/", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
                };
                core.NewWindowRequested += (s, e) => { e.Handled = true; };
                core.WebMessageReceived += (s, e) =>
                {
                    string text = null;
                    try { text = e.TryGetWebMessageAsString(); } catch { }
                    if (text != null) Dispatcher.BeginInvoke(new Action(() => WindowBridge.Handle(this, text)));
                };
                core.Navigate(PageUrl);
                Log.Write("window: started in " + (int)(DateTime.UtcNow - startedAt).TotalMilliseconds + " ms");
            }
            catch (Exception ex) when (web == null || _web == web)
            {
                Log.Write("window failed: " + ex);
                _status.Text = "The DeepCarve window could not start.\n\n" + ex.Message + "\n\nDetails: " + Log.FilePath;
                Content = _status;
            }
            catch (Exception ex) { Log.Write("window: a let-go browser stopped starting: " + ex.Message); }
        }

        /// <summary>The page said "ready": the lists, the subscription and the first view.</summary>
        internal void PageReady()
        {
            _ready = true;
            PageHasKeyboard = false;   // a new page tells again right after "ready" when it has the keyboard
            _lastView = _lastPatch = null;
            _postedBusy = null;   // a new page is not busy: tell it again when a tool still is
            try { Post(WindowPanel.Start()); }
            catch (Exception ex) { Log.Write("window: start lists not sent: " + ex.Message); }
            Post(Subscription());
            PostBusy();
            Post(UpdateMessage(Updates.UpdateService.Current));   // a note already there (the check ran before the window)
            WindowWatch.Now();
        }

        /// <summary>
        /// The page opened a tab: the slow checks for it come now. The page also tells its tab with every new kind of view;
        /// when that is the tab the last patch was made for, nothing more is read.
        /// </summary>
        internal void PageTab(string kind, string tab)
        {
            if (string.IsNullOrEmpty(kind)) return;
            var before = TabOf(kind);
            _tabs[kind] = tab;
            if (kind == _kind && TabOf(kind) != before)
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => PatchNow(_seq, force: true)));
        }

        private string TabOf(string kind)
        {
            if (kind != null && _tabs.TryGetValue(kind, out var t) && t != null) return t;
            var remembered = WindowMemory.Tab(kind);
            return WindowKinds.TabFor(kind, remembered);
        }

        // ------------------------------------------------------------------ refresh (from WindowWatch's timer)

        /// <summary>
        /// Reads the selection and posts the view (only when it is not byte-for-byte the last one), then the slow checks
        /// for the open tab a moment later as a patch. Runs on CorelDRAW's thread, never inside a CorelDRAW event.
        /// </summary>
        internal void Refresh()
        {
            if (!_ready || Busy) return;
            var started = DateTime.UtcNow;
            var sel = WindowRead.Read();
            _kind = sel.Kind;
            var view = WindowRead.View(sel, _seq + 1);
            var key = (string)view["selKey"] ?? sel.Kind;
            var copy = (JObject)view.DeepClone();
            copy["seq"] = 0;
            var json = copy.ToString(Formatting.None);
            long seq;
            if (json == _lastView) seq = _seq;   // nothing new: not posted, the slow checks may still have changed
            else
            {
                seq = ++_seq;
                _lastView = json;
                _lastPatch = null;
                Book.Add(seq, key);
                Book.AddShapes(seq, WindowRead.ShapesKey(sel));   // the shapes this view shows (the ids just read)
                Post(view);
            }
            _readSel = sel; _readSeq = seq;   // the slow checks below use this read
            var ms = (DateTime.UtcNow - started).TotalMilliseconds;
            if (ms > 50) Log.Write("window: slow view (" + sel.Kind + ", " + sel.Count + " shapes): " + (int)ms + " ms");
            // the slow checks on a second tick (the page shows "Checking…" meanwhile)
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => PatchNow(seq, force: false)));
        }

        private void PatchNow(long seq, bool force)
        {
            try
            {
                if (!_ready || seq != _seq || Busy) return;   // a newer view is on its way
                if (WindowWatch.Coalescer != null && WindowWatch.Coalescer.Pending) return;   // the selection is changing
                // right after a refresh nothing has changed since (no event is pending): its read is used, not a second
                // one; a tab opened later reads the selection again
                var sel = !force && _readSel != null && _readSeq == seq ? _readSel : WindowRead.Read();
                _readSel = null;
                if (sel.Kind == WindowKinds.Many || sel.Kind == WindowKinds.NoDoc) return;
                var patch = WindowRead.Patch(sel, TabOf(sel.Kind), seq);
                if (patch == null) return;
                var json = patch.ToString(Formatting.None);
                if (!force && json == _lastPatch) return;
                _lastPatch = json;
                Post(patch);
            }
            catch (Exception ex) { Log.Write("window: slow checks not sent: " + ex.Message); }
        }

        /// <summary>A DeepCarve tool started or finished (the page grays its fields meanwhile).</summary>
        internal void ToolBusy(bool on)
        {
            _toolBusy = on;
            PostBusy();
        }

        /// <summary>A tool waits for clicks on the drawing: the page shows this instruction (null when it is done).</summary>
        internal void ClickBusy(string why)
        {
            _clickWhy = string.IsNullOrEmpty(why) ? null : why;
            PostBusy();
        }

        /// <summary>The page's busy note from both sources: the click instruction wins while it is set. Posted only when it changes.</summary>
        private void PostBusy()
        {
            if (!_ready) return;
            var why = _clickWhy ?? (_toolBusy ? ToolWorkingWords : null);
            if (why == _postedBusy) return;
            _postedBusy = why;
            Post(WindowMessages.Busy(why != null, why));
        }

        // ------------------------------------------------------------------ posting

        /// <summary>Sends a message to the page (from any thread; posted on CorelDRAW's thread).</summary>
        internal void Post(object o)
        {
            var json = o is JToken t ? t.ToString(Formatting.None) : JsonConvert.SerializeObject(o, WindowMessages.Json);
            if (Dispatcher.CheckAccess()) PostText(json);
            else Dispatcher.BeginInvoke(new Action(() => PostText(json)));
        }

        private void PostText(string json)
        {
            if (Spy != null) { Spy(json); return; }
            try { _web?.CoreWebView2?.PostWebMessageAsString(json); }
            catch (Exception ex) { Log.Write("window: post failed: " + ex.Message); }
        }
    }
}
