using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The DeepCarve Tools docker: a second docker (Addon\AppUI.xslt) that shows ui\tools.html, the panels of the
    /// design tools (Granite, Panels, Lettering, Plot) and the Help tab (the knowledge base, ui\help\).
    /// </summary>
    public sealed class ToolsDocker : UserControl
    {
        public const string DockerGuid = "5b0f3c51-8d2e-4b8f-9a63-2f7c1d4e6a90";

        private static ToolsDocker _newest;
        private static string _pendingPanel;

        private readonly TextBlock _status;
        private WebView2 _web;
        private bool _started, _ready;

        public ToolsDocker() : this(null) { }

        public ToolsDocker(object app)
        {
            DockerUI.UseAddonFolder();
            ToolKit.Use(app);
            try { Workspace.DeepCarveMenu.Register(app); }   // the DeepCarve menu works with only this docker open
            catch (Exception ex) { Log.Write("tools: DeepCarve menu not registered: " + ex.Message); }
            Background = Brushes.White;
            MinWidth = 280; MinHeight = 320;
            Width = double.NaN; Height = double.NaN;
            HorizontalAlignment = HorizontalAlignment.Stretch; VerticalAlignment = VerticalAlignment.Stretch;
            _status = new TextBlock { Text = "Loading DeepCarve Tools…", Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80)) };
            Content = _status;
            FloatKeeper.Watch(this, "tools");   // floating: kept inside CorelDRAW's window (never docked ones)
            CrashGuard.Watch(this);               // crash review 2026-12-09: the safety net's note shows over this docker
            Loaded += async (s, e) =>
            {
                try
                {
                    _newest = this;
                    if (_started) { Rehook(); Flush(); return; }
                    await StartAsync();
                }
                catch (Exception ex) { CrashGuard.Caught("tools: opening the docker", ex, this); }
            };
            // closed or moved: CorelDRAW's and the add-on's news are no longer heard (an older control is then let go)
            Unloaded += (s, e) => Unhook();
            // shown again (after being closed or behind another docker): a selection change missed meanwhile is sent now
            IsVisibleChanged += (s, e) => { if (IsVisible) Flush(); };
        }

        // ------------------------------------------------------------------ news from CorelDRAW and the add-on

        private bool _hooked;
        private bool _openWhenUnhooked;   // the subscription lock when the news stopped (told again if it changed meanwhile)

        private void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            ToolPaths.FoldersChanged += OnFolders;
            DocumentEvents.SelectionChanged += OnSelection;
            SubscriptionLock.Changed += OnSubscription;
        }

        private void Unhook()
        {
            if (!_hooked) return;
            _hooked = false;
            ToolPaths.FoldersChanged -= OnFolders;
            DocumentEvents.SelectionChanged -= OnSelection;
            SubscriptionLock.Changed -= OnSubscription;
            _openWhenUnhooked = SubscriptionLock.IsOpen;
        }

        // loaded again after an Unloaded: the news is heard again, and what was missed meanwhile is caught up
        private void Rehook()
        {
            if (_hooked) return;
            Hook();
            OnFolders(null);
            _selectionMissed = true;   // sent by Flush (once the page is ready)
            if (SubscriptionLock.IsOpen != _openWhenUnhooked) OnSubscription();
        }

        // a folder changed on the Settings page: the library addresses follow it (no restart needed)
        private void OnFolders(string key)
        {
            if (_newest != this) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { var c = _web?.CoreWebView2; if (c != null) MapLibraries(c); }
                catch (Exception ex) { Log.Write("tools docker: library folders not mapped again: " + ex.Message); }
            }));
        }

        private void OnSelection()
        {
            if (_newest != this) return;
            // a hidden docker's page does not refresh on every click (the Plot tab scans every shape on the page);
            // it is told once when shown again (Flush)
            if (Hidden) { _selectionMissed = true; return; }
            Post(new { type = "selection" });
        }

        // the subscription lock changed (signed in with an active subscription, or not): the page shows or hides its note
        private void OnSubscription()
        {
            if (_newest != this) return;
            bool open = SubscriptionLock.Open(out var why);
            Post(new { type = "subscription", locked = !open, message = open ? null : why });
        }

        /// <summary>
        /// Opens the docker (if closed) on this tab: "fills" (also "granite"), "finishes" (the Finishes &amp; colors tab;
        /// also "finish", "colors", "paint", "paints"), "panels", "lettering" (also "letters",
        /// "text"), "shapes", "plot", "help", or "help/&lt;article&gt;" for one article of the knowledge base (ui\help\).
        /// "settings" opens the DeepCarve Settings docker (SettingsDocker), as DeepCarveCommands "settings" does.
        /// </summary>
        public static void Show(string panel)
        {
            panel = TabId(panel);
            // the Shapes tab is retired: the Shape Builder has its own docker (opens the selected stone for editing)
            if (panel == "shapes") { ShapeBuilder.ShapeBuilderDocker.Show("edit"); return; }
            if (panel == "settings") { OpenSettings(); return; }
            if (panel.StartsWith("settings/")) { OpenSettings(panel.Substring(9)); return; }
            _pendingPanel = panel;
            try { ToolKit.App?.FrameWork.ShowDocker(DockerGuid); }
            catch (Exception ex) { Log.Write("tools: docker not shown: " + ex.Message); }
            _newest?.Flush();
        }

        /// <summary>
        /// Opens the DeepCarve Settings docker (if closed), at one section when named ("granite",
        /// "panels", "lettering", "shapes", "plot"...): the cog and the Settings links of this docker.
        /// </summary>
        public static void OpenSettings(string section = null)
        {
            section = (section ?? "").Trim().ToLowerInvariant();
            if (section == "fills" || section == "fill") section = "granite";
            if (!System.Text.RegularExpressions.Regex.IsMatch(section, "^[a-z0-9-]{0,40}$")) section = "";
            try { Workspace.DeepCarveCommands.Run(section.Length == 0 ? "settings" : "settings:" + section); }
            catch (Exception ex) { Log.Write("tools: settings not opened: " + ex.Message); }
        }

        // the names other code and older menus use for a tab -> the page's tab id
        private static string TabId(string panel)
        {
            var p = (panel ?? "").Trim();
            if (p.Length == 0) return "fills";
            var lower = p.ToLowerInvariant();
            if (lower.StartsWith("help/")) return "help/" + p.Substring(5);
            if (lower.StartsWith("settings/") || lower.StartsWith("settings:")) return "settings/" + lower.Substring(9);
            switch (lower)
            {
                case "granite": case "fill": case "fills": return "fills";
                case "finishes": case "finish": case "colors": case "colours": case "paint": case "paints": return "finishes";
                case "letters": case "text": case "lettering": return "lettering";
                case "shape": case "shapes": return "shapes";
                case "panel": case "panels": return "panels";
                case "help": case "kb": case "knowledge": return "help";
                default: return lower;
            }
        }

        /// <summary>Sends news to a panel's page script: DCT.on(panel, name, fn) receives it.</summary>
        public static void Push(string panel, string name, object payload)
        {
            _newest?.Post(new { type = "event", panel, name, payload });
        }

        public static bool Visible
        {
            get { try { return ToolKit.App != null && ToolKit.App.FrameWork.IsDockerVisible(DockerGuid); } catch { return false; } }
        }

        private void Flush()
        {
            if (_ready && _selectionMissed) { _selectionMissed = false; Post(new { type = "selection" }); }
            if (!_ready || _pendingPanel == null) return;
            var p = _pendingPanel; _pendingPanel = null;
            Post(new { type = "show", panel = p });
        }

        private bool _selectionMissed;

        // true only when CorelDRAW says the docker is not shown (not known = shown, so the page never misses news)
        private static bool Hidden
        {
            get { try { var app = ToolKit.App; return app != null && !app.FrameWork.IsDockerVisible(DockerGuid); } catch { return false; } }
        }

        private string _mappedOwn;

        /// <summary>dclib.local = the DeepCarve folder (granite thumbnails from Granite Textures and Granite Fills).
        /// Mapped again only when the folder setting points somewhere else.</summary>
        private void MapLibraries(CoreWebView2 core)
        {
            if (WebHost.MapOwnFolder(core, ref _mappedOwn)) Log.Write("tools docker: DeepCarve folder mapped again");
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
                CrashGuard.WatchWeb(core, "tools");
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.SetVirtualHostNameToFolderMapping("deepcarve.local", Path.Combine(folder, "ui"), CoreWebView2HostResourceAccessKind.Allow);
                // the DeepCarve folder (granite thumbnails)
                MapLibraries(core);
                // only our own pages: links elsewhere are not followed, and no other windows open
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
                // the folders, the selection and the subscription lock (taken off again on Unloaded)
                if (IsLoaded) Hook();
                core.Navigate("https://deepcarve.local/tools.html");
                Log.Write("tools docker started");
            }
            catch (Exception ex)
            {
                Log.Write("tools docker failed: " + ex);
                _status.Text = "DeepCarve Tools could not start.\n\n" + ex.Message + "\n\nDetails: " + Log.FilePath;
                Content = _status;
            }
        }

        // {id, panel, action, args} -> {type:"reply", id, ok, result | error}
        private void Handle(string text)
        {
            JObject msg;
            try { msg = JObject.Parse(text); } catch { return; }
            var type = (string)msg["type"];
            if (type == "ready")
            {
                _ready = true;
                // the tool buttons of the Panels and Lettering tabs take their captions from ToolCatalog (as the toolbar)
                try { Post(new { type = "captions", captions = ToolCatalog.Captions(ToolCatalog.All.Select(t => t.Id)) }); }
                catch (Exception ex) { Log.Write("tools docker: captions not sent: " + ex.Message); }
                Flush();
                return;
            }
            if (type == "openSettings") { OpenSettings((string)msg["section"]); return; }   // the cog: one Settings page, in the main docker
            if (type == "openShapeBuilder") { ShapeBuilder.ShapeBuilderDocker.Show("edit"); return; }   // old "show shapes" links
            if (type == "signIn") { SubscriptionLock.SignIn(); return; }   // the Sign in button of the "locked" note
            if (type != "call") return;
            var id = (string)msg["id"];
            var panelName = (string)msg["panel"];
            var action = (string)msg["action"];
            // every panel action runs or prepares a DeepCarve tool: it needs an active subscription (Help never calls here)
            if (!SubscriptionLock.Open(out var why))
            {
                Post(new { type = "reply", id, ok = false, error = why, stop = true, locked = true });
                return;
            }
            try
            {
                var panel = ToolPanels.Find(panelName);
                if (panel == null) throw new ToolStop("This panel is not available.");
                object result;
                using (ToolCatalog.BeginActive()) result = panel.Handle(action, msg["args"] as JObject ?? new JObject());
                Post(new { type = "reply", id, ok = true, result });
            }
            catch (Exception ex)
            {
                var inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                if (!(inner is ToolStop)) { Log.Write("tools: " + panelName + "." + action + " failed: " + inner); ToolKit.Redraw(); }
                Post(new { type = "reply", id, ok = false, error = inner is ToolStop ? inner.Message : "This did not work: " + inner.Message, stop = inner is ToolStop });
            }
        }

        private void Post(object o)
        {
            var json = JsonConvert.SerializeObject(o);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { _web?.CoreWebView2?.PostWebMessageAsString(json); }
                catch (Exception ex) { Log.Write("tools: post failed: " + ex.Message); }
            }));
        }
    }
}
