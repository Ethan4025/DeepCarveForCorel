using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeepCarve.Corel.Tools;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Pricing
{
    /// <summary>
    /// The DeepCarve Pricing docker (Addon\AppUI.xslt, its own WebView2, as the 3D Proof docker; docs\Pricing-Docker-Plan.md
    /// E2): ui\pricing.html shows the shop's table of our colours, finishes and services against DeepCarve's names, and the
    /// weekly copy of DeepCarve's price lists (Sync now). It never writes to DeepCarve; the page's calls go to PricingHost.
    /// </summary>
    public sealed class PricingDocker : UserControl
    {
        public const string DockerGuid = "27d89efd-77ca-4894-b5a4-e027d1d65f2a";
        private const string Origin = "https://deepcarve.local/";
        private const string PageUrl = Origin + "pricing.html";

        private readonly TextBlock _status;
        private WebView2 _web;
        private bool _started;

        public PricingDocker() : this(null) { }

        public PricingDocker(object app)
        {
            DockerUI.UseAddonFolder();
            ToolKit.Use(app);
            try { Workspace.DeepCarveMenu.Register(app); }   // the DeepCarve menu works with only this docker open
            catch (Exception ex) { Log.Write("pricing: DeepCarve menu not registered: " + ex.Message); }
            Background = Brushes.White;
            MinWidth = 320; MinHeight = 320;
            Width = double.NaN; Height = double.NaN;
            HorizontalAlignment = HorizontalAlignment.Stretch; VerticalAlignment = VerticalAlignment.Stretch;
            _status = new TextBlock { Text = "Loading DeepCarve Pricing", Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80)) };
            Content = _status;
            FloatKeeper.Watch(this, "pricing");   // floating: kept inside CorelDRAW's window (never docked ones)
            CrashGuard.Watch(this);                // crash review 2026-12-09: the safety net's note shows over this docker
            Loaded += async (s, e) =>
            {
                try { if (!_started) await StartAsync(); }
                catch (Exception ex) { CrashGuard.Caught("pricing: opening the docker", ex, this); }
            };
        }

        /// <summary>Opens the Pricing docker (DeepCarve &gt; Pricing).</summary>
        public static void Show(bool front)
        {
            try { ToolKit.App?.FrameWork.ShowDocker(DockerGuid); }
            catch (Exception ex) { Log.Write("pricing: docker not shown: " + ex.Message); }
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
                CrashGuard.WatchWeb(core, "pricing");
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
                    // only the Pricing page itself talks to the add-on
                    string source = null, text = null;
                    try { source = e.Source; } catch { }
                    if (source == null || !source.StartsWith(PageUrl, StringComparison.OrdinalIgnoreCase)) return;
                    try { text = e.TryGetWebMessageAsString(); } catch { }
                    if (text != null) Dispatcher.BeginInvoke(new Action(() => Handle(text)));
                };
                core.Navigate(PageUrl);
                Log.Write("pricing docker started");
            }
            catch (Exception ex)
            {
                Log.Write("pricing docker failed: " + ex);
                _status.Text = "DeepCarve Pricing could not start.\n\n" + ex.Message + "\n\nDetails: " + Log.FilePath;
                Content = _status;
            }
        }

        // crash review 2026-12-09 (0.1.5): the page's message runs whole inside one catch, so no error in it can end CorelDRAW
        private async void Handle(string text)
        {
            try { await HandleAsync(text); }
            catch (Exception ex) { CrashGuard.Caught("pricing: a page message", ex, this); }
        }

        // {type:"call", id, panel:"pr", action, args} -> {type:"reply", id, ok, result | error, stop}
        private async Task HandleAsync(string text)
        {
            JObject msg;
            try { msg = PricingSync.Parse(text); } catch { return; }
            switch ((string)msg["type"])
            {
                case "ready": return;
                case "signIn": SubscriptionLock.SignIn(); return;
                case "openHelp": ToolsDocker.Show("help/pricing"); return;
                case "call": break;
                default: return;
            }
            var id = (string)msg["id"];
            var action = (string)msg["action"] ?? "";
            var args = msg["args"] as JObject ?? new JObject();
            if ((string)msg["panel"] != "pr") { Post(new { type = "reply", id, ok = false, error = "This page cannot ask that.", stop = true }); return; }
            // the same subscription lock as the other dockers: only hello is answered when locked
            if (action != "hello" && !SubscriptionLock.Open(out var why))
            {
                Post(new { type = "reply", id, ok = false, error = why, stop = true, locked = true });
                return;
            }
            try
            {
                var env = PricingHost.Live();
                var result = PricingHost.IsAsync(action) ? await PricingHost.CallAsync(action, args, env) : PricingHost.Call(action, args, env);
                Post(new { type = "reply", id, ok = true, result });
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                if (!(inner is ToolStop)) Log.Write("pricing: " + action + " failed: " + inner);
                Post(new { type = "reply", id, ok = false, error = inner is ToolStop ? inner.Message : "This did not work (details in the log). Try again.", stop = inner is ToolStop });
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
                    catch (Exception ex) { Log.Write("pricing: post failed: " + ex.Message); }
                }));
            }
            catch (Exception ex) { Log.Write("pricing: message not made for the page: " + ex.Message); }
        }
    }
}
