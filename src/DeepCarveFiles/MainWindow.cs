using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeepCarve.Corel;
using DeepCarve.Corel.Artboards;
using DeepCarve.Corel.Proofs;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace DeepCarve.Files
{
    public sealed class MainWindow : Window
    {
        private static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;

        private readonly FilesSettings _settings = FilesSettings.Load();
        private readonly TextBlock _status;
        private readonly Border _frame;                    // the resize band and gray edge around the page (WindowFrame.cs)
        private WebView2 _web;
        private FilesBridge _bridge;
        private bool _started;

        public MainWindow()
        {
            Title = Program.Title;
            Background = Brushes.White;
            MinWidth = 320; MinHeight = 420;
            Width = Clamp(_settings.Width, MinWidth, 4000, 440);
            Height = Clamp(_settings.Height, MinHeight, 4000, 760);
            PlaceOnScreen();
            Topmost = _settings.KeepOnTop;                 // above other programs; minimizes like any window
            try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/app.ico", UriKind.Absolute)); }
            catch (Exception ex) { Log.Write("files: window icon: " + ex.Message); }

            // No Windows title bar: the page draws DeepCarve's own (More, Pin, Minimize, Exit) and asks for the window
            // actions through the bridge; the WPF band around the page resizes the window (WindowFrame.cs).
            WindowFrame.Attach(this);

            _status = new TextBlock
            {
                Text = "Loading DeepCarve",
                Margin = new Thickness(16),
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80))
            };
            _frame = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xc9, 0xd1, 0xdc)),
                Child = _status
            };
            FitFrame();
            Content = _frame;
            // before the page is up (or when it could not start) there is no top bar: the window moves by its blank area
            _frame.MouseLeftButtonDown += (s, e) =>
            {
                if (_web != null && _frame.Child == _web) return;
                try { if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; else DragMove(); }
                catch (InvalidOperationException) { /* the button was already let go */ }
            };
            Loaded += async (s, e) => await StartAsync();
            Closing += (s, e) => SaveBounds();
            // Pinned (Keep on top), the window still minimizes to the taskbar like any other. Windows can drop the
            // on-top flag of a window brought back from the taskbar, so it is set again on every restore.
            StateChanged += (s, e) =>
            {
                FitFrame();
                if (WindowState == WindowState.Minimized || !_settings.KeepOnTop) return;
                Topmost = false; Topmost = true;
            };
            Log.Write("files: window created");
        }

        /// <summary>Normal size: a gray edge and a band that resizes the window. Maximized: neither (nothing to resize,
        /// and the page reaches the screen's edges).</summary>
        private void FitFrame()
        {
            bool max = WindowState == WindowState.Maximized;
            _frame.BorderThickness = new Thickness(max ? 0 : 1);
            _frame.Padding = new Thickness(max ? 0 : WindowFrame.Edge - 1);
        }

        private static double Clamp(double v, double min, double max, double fallback)
            => double.IsNaN(v) || double.IsInfinity(v) ? fallback : Math.Max(min, Math.Min(max, v));

        /// <summary>Where it was last time if that is still on a screen; otherwise at the right edge of the work area.</summary>
        private void PlaceOnScreen()
        {
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            double vr = vl + SystemParameters.VirtualScreenWidth, vb = vt + SystemParameters.VirtualScreenHeight;
            var work = SystemParameters.WorkArea;          // of the main screen only
            bool known = !double.IsNaN(_settings.Left) && !double.IsNaN(_settings.Top)
                         && _settings.Left + 80 < vr && _settings.Left + Width - 80 > vl
                         && _settings.Top >= vt - 8 && _settings.Top + 40 < vb;
            // A remembered size may be for a taller second screen; only a first placement is fitted to the main one.
            if (known) Height = Math.Min(Height, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
            else if (Height > work.Height) Height = Math.Max(MinHeight, work.Height);
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = known ? _settings.Left : work.Right - Width - 16;
            Top = known ? _settings.Top : work.Top + Math.Max(0, (work.Height - Height) / 2);
        }

        private void SaveBounds()
        {
            try
            {
                var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
                if (!b.IsEmpty && b.Width > 0) { _settings.Left = b.Left; _settings.Top = b.Top; _settings.Width = b.Width; _settings.Height = b.Height; }
                _settings.Save();
            }
            catch (Exception ex) { Log.Write("files: could not save the window position: " + ex.Message); }
        }

        private async Task StartAsync()
        {
            if (_started) return;
            _started = true;
            try
            {
                AddonRuntime.EnsureStarted();

                WebHost.EnsureLoader(AppDir);

                var ui = Path.Combine(AppDir, "ui");
                if (!File.Exists(Path.Combine(ui, "index.html")))
                    throw new FileNotFoundException("The ui folder is missing beside DeepCarveFiles.exe. Keep the program in its DeepCarve folder.");

                // Its own browser data folder: the docker inside CorelDRAW may be running at the same time.
                var userData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "WebView2Files");
                Directory.CreateDirectory(userData);

                _web = new WebView2();
                _frame.Child = _web;
                var env = await CoreWebView2Environment.CreateAsync(null, userData);
                await _web.EnsureCoreWebView2Async(env);

                // The DeepCarve sign-in lives in this browser's data folder: reading it starts now.
                AddonRuntime.Session.Attach(_web.CoreWebView2, env, () => new System.Windows.Interop.WindowInteropHelper(this).Handle);

                // the local documents folder: this program's own setting first (Settings > Local documents folder)
                LocalFiles.OwnSetting = () => _settings.LocalFolder;
                _bridge = new FilesBridge(AddonRuntime.Client, new ProofService(null), _settings, this, PostToPage,
                    () => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { _web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.System); }
                        catch (Exception ex) { Log.Write("files: print error: " + ex.Message); }
                    })));
                _web.CoreWebView2.WebMessageReceived += async (s, e) =>
                {
                    try
                    {
                        string json;
                        try { json = e.TryGetWebMessageAsString(); }
                        catch
                        {
                            // not sent as a plain string: the same text, wrapped as a JSON string
                            json = e.WebMessageAsJson;
                            if (json != null && json.StartsWith("\"")) json = JsonConvert.DeserializeObject<string>(json);
                        }
                        // A file dropped on the page arrives beside the message: only the host can read its path.
                        string dropped = null;
                        try
                        {
                            var extra = e.AdditionalObjects;
                            if (extra != null)
                                foreach (var o in extra)
                                    if (o is CoreWebView2File f) { dropped = f.Path; break; }
                        }
                        catch (Exception ex) { Log.Write("files: dropped file unreadable: " + ex.Message); }
                        await WebBridge.OnUiContext(Dispatcher, () => _bridge.HandleMessageAsync(json, dropped));
                    }
                    catch (Exception ex) { Log.Write("files: bridge error: " + ex); }
                };
                // signed in or out of DeepCarve: the page shows it and loads the orders again
                AddonRuntime.Connection.ConnectionChanged += (s, connected) => PostToPage(WebBridge.ConnectionEvent(AddonRuntime.Client));

                // Links never replace the page or open more windows of this program.
                _web.CoreWebView2.NewWindowRequested += (s, e) => e.Handled = true;
                _web.CoreWebView2.NavigationStarting += (s, e) =>
                {
                    if (!e.Uri.StartsWith("https://deepcarve.local/", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
                };

                // More > Check order layout (OrderLayoutProbe.cs): added by this program only, the shared page is not changed
                await _web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(OrderLayoutProbe.PageScript);

                _web.CoreWebView2.SetVirtualHostNameToFolderMapping("deepcarve.local", ui, CoreWebView2HostResourceAccessKind.Allow);
                _web.CoreWebView2.Navigate("https://deepcarve.local/index.html?app=files");
                Log.Write("files: WebView2 started, runtime " + env.BrowserVersionString);
            }
            catch (Exception ex)
            {
                Log.Write("files: startup failed: " + ex);
                _status.Text = "DeepCarve Files could not start.\n\n" + ex.Message +
                               "\n\nIf the Microsoft WebView2 runtime is missing, install the \"Evergreen\" runtime from Microsoft and start this program again." +
                               "\n\nDetails: " + Log.FilePath +
                               "\n\nTo close this window, press Alt+F4, or right-click DeepCarve Files on the taskbar and choose Close window.";
                _frame.Child = _status;
            }
        }

        private void PostToPage(string json)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { _web?.CoreWebView2?.PostWebMessageAsString(json); }
                catch (Exception ex) { Log.Write("files: post error: " + ex.Message); }
            }));
        }
    }
}
