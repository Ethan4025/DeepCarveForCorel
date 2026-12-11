using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeepCarve.Shared;
using Microsoft.Web.WebView2.Core;

namespace DeepCarve.Licensing
{
    /// <summary>The prompt's parts: the message, the key box, Sign in, the website and the support line (WPF, no XAML).</summary>
    internal sealed class PromptPanel : StackPanel
    {
        private static readonly Brush Navy = new SolidColorBrush(Color.FromRgb(0x0f, 0x24, 0x3d));
        private readonly TextBlock _message = Text("", 14, true);
        private readonly TextBlock _status = Text("", 12, false);
        private readonly TextBox _key = new TextBox { FontSize = 15, Padding = new Thickness(6, 4, 6, 4), MaxLength = 24, CharacterCasing = CharacterCasing.Upper };
        private readonly Button _activate = MakeButton("Start my trial", true);
        private readonly Button _signIn = MakeButton("Sign in", true);
        private readonly StackPanel _keyRow = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        private bool _busy;

        /// <summary>Set when the window should close (the trial is on).</summary>
        public Action Done { get; set; }

        public PromptPanel(bool askKey)
        {
            Margin = new Thickness(16);
            Children.Add(Text("DeepCarve", 20, true, Navy));
            _message.Margin = new Thickness(0, 8, 0, 0);
            Children.Add(_message);

            _keyRow.Children.Add(Text("Trial key (from your deepcarve.design account page):", 12, false));
            _key.Margin = new Thickness(0, 4, 0, 6);
            _keyRow.Children.Add(_key);
            _keyRow.Children.Add(_activate);
            _keyRow.Visibility = askKey ? Visibility.Visible : Visibility.Collapsed;
            Children.Add(_keyRow);
            _activate.Click += async (s, e) => await Activate();
            _key.KeyDown += async (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) await Activate(); };

            var sub = Text(askKey ? "Already a DeepCarve subscriber?" : "", 12, false);
            sub.Margin = new Thickness(0, 14, 0, 4);
            if (askKey) Children.Add(sub);
            var row = new WrapPanel();
            row.Children.Add(_signIn);
            var site = MakeButton("Visit deepcarve.online", false);
            site.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(site);
            Children.Add(row);
            _signIn.Click += async (s, e) => await SignIn();
            site.Click += (s, e) => Open(LicenseWords.Website);

            var support = Text(LicenseWords.Support, 12, false);
            support.Margin = new Thickness(0, 14, 0, 0);
            Children.Add(support);
            _status.Margin = new Thickness(0, 10, 0, 0);
            _status.Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80));
            Children.Add(_status);
        }

        public string Message { set => _message.Text = value ?? ""; }

        private async Task Activate()
        {
            if (_busy) return;
            _busy = true; _activate.IsEnabled = _signIn.IsEnabled = false;
            _status.Text = "Checking the key with deepcarve.design...";
            try
            {
                var words = await LicenseGate.ActivateAsync(_key.Text);
                if (words == null)
                {
                    var ends = LicenseGate.Current().TrialEnds;
                    _status.Text = LicenseWords.Activated + (ends.HasValue ? ends.Value.ToLocalTime().ToString("MMMM d, yyyy") : "in 30 days") + ".";
                    MessageBox.Show(Window.GetWindow(this), _status.Text, "DeepCarve", MessageBoxButton.OK, MessageBoxImage.Information);
                    Done?.Invoke();
                }
                else _status.Text = words;
            }
            catch (Exception ex) { _status.Text = LicenseWords.BadRequest + " (" + ex.GetType().Name + ")"; }
            finally { _busy = false; _activate.IsEnabled = _signIn.IsEnabled = true; }
        }

        private async Task SignIn()
        {
            if (_busy) return;
            _busy = true; _activate.IsEnabled = _signIn.IsEnabled = false;
            try
            {
                var owner = Window.GetWindow(this);
                var words = await RestoreFlow.RunAsync(c => SignInWindow.AskAsync(owner), line => Dispatcher.Invoke(() => _status.Text = line), CancellationToken.None);
                _status.Text = words ?? "";
            }
            catch (Exception ex) { _status.Text = ex.Message + " " + LicenseWords.Support; }
            finally { _busy = false; _activate.IsEnabled = _signIn.IsEnabled = true; }
        }

        internal static void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); } catch { /* no browser */ }
        }

        private static TextBlock Text(string s, double size, bool bold, Brush color = null) => new TextBlock
        {
            Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Segoe UI"),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = color ?? Brushes.Black,
        };

        private static Button MakeButton(string s, bool main) => new Button
        {
            Content = s, Padding = new Thickness(14, 6, 14, 6), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left,
            Background = main ? Navy : Brushes.White, Foreground = main ? Brushes.White : Navy, BorderBrush = Navy,
        };
    }

    /// <summary>The window that asks for the trial key (first run, or a locked tool run).</summary>
    internal sealed class KeyPrompt : Window
    {
        private static KeyPrompt _open;

        public static void ShowFor(GateDecision d)
        {
            if (_open != null) { _open.Activate(); return; }
            bool askKey = d.State == GateState.NeedsKey || d.State == GateState.Offline;
            var w = new KeyPrompt(askKey) { };
            w._panel.Message = d.Words ?? LicenseWords.NeedsKey;
            _open = w;
            w.Closed += (s, e) => _open = null;
            w.Show();
            w.Activate();
        }

        private readonly PromptPanel _panel;

        private KeyPrompt(bool askKey)
        {
            Title = "DeepCarve";
            Width = 460;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            _panel = new PromptPanel(askKey) { Done = Close };
            Content = _panel;
        }
    }

    /// <summary>
    /// What CorelDRAW shows in the DeepCarve docker after the working files were removed (Locked\AppUI.xslt hosts it in
    /// the DeepCarve Orders docker's place, so the DeepCarve workspace shows it where DeepCarve was).
    /// </summary>
    public sealed class LockedDocker : UserControl
    {
        public LockedDocker()
        {
            Background = Brushes.White;
            var panel = new PromptPanel(false) { Message = LicenseWords.Ended };
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel };
        }
    }

    /// <summary>
    /// deepcarve.online's own sign-in page in a window (WPF WebView2), as the small setup's sign-in (src\DeepCarveSetup\
    /// WebSetup.cs SignInForm): the password goes to deepcarve.online only and is never read here; the window closes when
    /// deepcarve.online confirms the sign-in, and hands the cookie text over for the one check. Nothing is kept or logged.
    /// The browser data is DeepCarve Files' own folder, so a kept sign-in there is found without typing.
    /// </summary>
    internal sealed class SignInWindow : Window
    {
        private readonly Microsoft.Web.WebView2.Wpf.WebView2 _web = new Microsoft.Web.WebView2.Wpf.WebView2();
        private readonly TextBlock _status = new TextBlock { Margin = new Thickness(10), TextWrapping = TextWrapping.Wrap };
        private readonly TaskCompletionSource<string> _done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly System.Windows.Threading.DispatcherTimer _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        private bool _closed, _checking;
        private static readonly System.Net.Http.HttpClient Http = TrialClient.MakeHttp();

        public static Task<string> AskAsync(Window owner)
        {
            var w = new SignInWindow();
            if (owner != null && owner.IsVisible) w.Owner = owner;
            w.Show();
            return w._done.Task;
        }

        private SignInWindow()
        {
            Title = "Sign in to DeepCarve";
            Width = 520; Height = 700;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var dock = new DockPanel();
            DockPanel.SetDock(_status, Dock.Bottom);
            dock.Children.Add(_status);
            dock.Children.Add(_web);
            Content = dock;
            _status.Text = "Looking for a DeepCarve sign-in on this PC.";
            _timer.Tick += async (s, e) => await SignedInAsync();
            Loaded += async (s, e) => await StartAsync();
            Closed += (s, e) => { _closed = true; _timer.Stop(); try { _web.Dispose(); } catch { } _done.TrySetResult(null); };
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern IntPtr LoadLibrary(string path);

        private async Task StartAsync()
        {
            try
            {
                var own = LicenseGate.OwnFolder;
                var loader = Path.Combine(own, "WebView2Loader.dll");
                if (!File.Exists(loader)) loader = Path.Combine(own, "runtimes", "win-x64", "native", "WebView2Loader.dll");
                if (File.Exists(loader)) LoadLibrary(loader);
                var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "WebView2Files");
                Directory.CreateDirectory(data);
                var env = await CoreWebView2Environment.CreateAsync(null, data);
                if (_closed) return;
                await _web.EnsureCoreWebView2Async(env);
                var core = _web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.NewWindowRequested += (s, e) => { e.Handled = true; if (SessionCheck.IsSitePage(e.Uri)) core.Navigate(e.Uri); };
                core.NavigationStarting += (s, e) => { if (!SessionCheck.IsSitePage(e.Uri)) e.Cancel = true; };
                core.NavigationCompleted += async (s, e) => await SignedInAsync();
                if (await SignedInAsync()) return;
                _status.Text = "Sign in with your active DeepCarve account (" + SessionCheck.ProductionDomain + "). Your password goes to DeepCarve only. This window closes by itself when you are signed in.";
                core.Navigate(SessionCheck.ProductionWeb + "/login");
                _timer.Start();
            }
            catch (Exception ex) { _status.Text = "The DeepCarve sign-in page could not be opened (" + ex.Message + "). Check the internet connection and try again."; }
        }

        private async Task<bool> SignedInAsync()
        {
            if (_closed || _checking || _web.CoreWebView2 == null) return false;
            _checking = true;
            try
            {
                var cookies = await _web.CoreWebView2.CookieManager.GetCookiesAsync(SessionCheck.ProductionWeb);
                var header = string.Join("; ", cookies.Select(c => c.Name + "=" + c.Value));
                if (header.Length == 0) return false;
                SessionCheck.Answer a;
                try { a = await SessionCheck.AskAsync(Http, SessionCheck.ProductionWeb, header, TimeSpan.FromSeconds(15)); }
                catch (Exception ex) when (ex is System.Net.Http.HttpRequestException || ex is OperationCanceledException) { return false; }
                if (_closed || SessionCheck.Judge(a, DateTime.UtcNow) != SessionCheck.State.SignedIn) return false;
                _done.TrySetResult(header);
                Close();
                return true;
            }
            finally { _checking = false; }
        }
    }
}
