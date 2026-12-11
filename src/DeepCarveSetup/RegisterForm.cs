using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeepCarve.Shared;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DeepCarve.Setup
{
    /// <summary>
    /// The registration setup's window (owner, 2026-12-11: "for now we just need the .exe to build an installer for the main
    /// version that is branded and collects emails and does not require a log in"; dist\DeepCarveSetup-Register.exe, built
    /// by tools\make-setup.ps1 -Register). Register, Download, Install, Done:
    ///   1. a welcome screen (where CorelDRAW is, the workspace and the shortcuts);
    ///   2. the owner's HubSpot form, unchanged (HubSpotForm.Snippet), in a browser inside this window, on a page of its own
    ///      that setup serves from memory at https://setup.deepcarve.example (so HubSpot's embed script runs as on a web
    ///      page). No page file is written to disk (owner, 2026-12-11, after a review: a page file in the temp folder could
    ///      be swapped for one that says "sent" without HubSpot). The person types first name, last name, company, phone
    ///      and email into HubSpot's own form; HubSpot keeps the contact. Setup never reads, keeps, logs or sends what was typed: the page passes only the
    ///      name of HubSpot's events, the form id and who sent them, judged by HubSpotForm.Judge;
    ///   3. when HubSpot reports the form as sent, the download starts by itself: the same flow, download, SHA-256 check
    ///      and install as the small setup (src\Shared\SetupFlow.cs with Register in place of the sign-in; InstallSteps.cs);
    ///   4. what was installed, and "restart CorelDRAW".
    /// No internet, or the form does not load: plain words and Try again. Nothing is downloaded or installed before HubSpot
    /// says the form went in; there is no way around the form (owner: registration first). Nothing is stored on this PC
    /// about the registration (no "registered" mark either). The browser's data folder is a new temp folder each run,
    /// deleted when setup closes.
    /// </summary>
    internal sealed class RegisterForm : Form
    {
        internal const string Host = "setup.deepcarve.example";
        internal const string PageUrl = "https://" + Host + "/register.html";
        /// <summary>The stand-in page, only ever loaded by the screenshots (Screenshots.cs): HubSpot's own fields as plain
        /// inputs, raising the same events. Served only to a window in picture mode (RegisterPage.For), never by setup
        /// itself, so it can't be a way around the real form.</summary>
        internal const string StandInUrl = "https://" + Host + "/stand-in.html";

        internal const string FormFailedWords =
            "The registration form could not be loaded. Check the internet connection, then press Try again. Nothing was downloaded.";
        internal const string NoBrowserWords =
            "The Microsoft WebView2 runtime was not found on this PC. The registration form needs it, and so does DeepCarve itself. " +
            "Install the \"Evergreen\" WebView2 runtime from Microsoft (developer.microsoft.com/microsoft-edge/webview2), then start setup again. Nothing was downloaded.";
        internal const string FormWords =
            "Fill in the form, scroll down and press Submit. The download of DeepCarve starts by itself when the form is sent.";
        internal const string RefusedWords =
            "The form was not sent. Check the fields the form marks, then send it again.";
        /// <summary>How long the form may take to show before setup says it could not be loaded.</summary>
        internal static TimeSpan LoadLimit = TimeSpan.FromSeconds(30);

        private readonly bool _picture;                 // made by Screenshots.cs: no flow, no download, no install
        private readonly BrandHeader _header = new BrandHeader("Registration setup");
        private readonly StepBar _stepBar = new StepBar("Register", "Download", "Install", "Done");
        private readonly Panel _content = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        private readonly Panel _footer = new Panel { Dock = DockStyle.Bottom, Height = 68, BackColor = Color.White };
        private readonly Label _footNote = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Brand.Muted };
        private readonly BrandButton _primary = new BrandButton("Register", true);
        private readonly BrandButton _secondary = new BrandButton("Cancel", false);

        // welcome
        private readonly TableLayoutPanel _welcome;
        private readonly TextBox _folder = new TextBox();
        private readonly BrandButton _browse = new BrandButton("Browse…", false);
        private readonly CheckBox _workspace = new CheckBox { Text = "Add the DeepCarve workspace (the DeepCarve menu and toolbar in CorelDRAW)", Checked = true, AutoSize = true };
        private readonly CheckBox _shortcut = new CheckBox { Text = "Add DeepCarve Files shortcuts to the desktop and the Start menu", Checked = true, AutoSize = true };
        private readonly Label _folderNote = new Label { AutoSize = true, ForeColor = Brand.Muted, Margin = new Padding(0, 4, 0, 16) };

        // the form
        private readonly Panel _formPage = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        private readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
        private readonly Label _formStatus = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = StatusHeight, Padding = new Padding(28, 2, 28, 2), ForeColor = Brand.Muted, BackColor = Brand.Soft, TextAlign = ContentAlignment.MiddleLeft };
        private const int StatusHeight = 64;   // two lines: HubSpot's Submit is often below the fold, so the line says to scroll
        private TaskCompletionSource<Registration> _form;
        private string _pageUrl;
        private string _dataFolder;
        private HubSpotForm.Watch _watch = new HubSpotForm.Watch();   // one per page load: after "ready", a late "could not load" is dropped
        private readonly System.Windows.Forms.Timer _loadTimer = new System.Windows.Forms.Timer();

        // download, install, done, problem
        private readonly TableLayoutPanel _progressPage, _donePage, _problemPage;
        private readonly Label _progressTitle = Title(""), _progressLine = Para(""), _doneTitle = Title(""), _doneList = Para(""), _doneNext = Para("");
        private readonly Label _problemTitle = Title("Setup stopped"), _problemText = Para("");
        private readonly ProgressBar _bar = new ProgressBar { Dock = DockStyle.Fill, Height = 12, Minimum = 0, Maximum = 100, Margin = new Padding(0, 6, 0, 18) };
        private readonly TextBox _log = new TextBox { Multiline = true, ReadOnly = true, TabStop = false, ScrollBars = ScrollBars.Vertical, BackColor = Brand.Soft, BorderStyle = BorderStyle.FixedSingle, Dock = DockStyle.Fill };

        private bool _busy, _registeredThisRun, _installing;
        private string _version;
        private Action _primaryAction, _secondaryAction;

        /// <param name="picture">Only for the screenshots: the window without its flow (nothing is downloaded or installed).</param>
        public RegisterForm(bool picture = false)
        {
            _picture = picture;
            Text = "DeepCarve for CorelDRAW - Registration setup";
            Icon = Brand.AppIcon() ?? Icon;
            Font = Brand.Text(10f);
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            // owner, 2026-12-11 (review): never taller than the screen at 125-200%. Sizes here are at 96 dpi and Windows Forms
            // scales them up (DeviceDpi stays 96: setup is DPI-aware per system), so the room is the work area divided by the
            // display scale, as the small setup does (Program.cs). 860 tall when there is room, so HubSpot's form and its
            // Submit button fit on a 1080p screen at 100%; lower screens scroll inside the form.
            ClientSize = new Size(760, Brand.FitHeight(860, 520, Screen.PrimaryScreen.WorkingArea.Height, Brand.Scale(this), 80));
            MinimumSize = new Size(620, 520);

            // the footer: a short note at the left, the buttons at the right
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(0, 14, 24, 0), BackColor = Color.White };
            _primary.Margin = new Padding(10, 0, 0, 0);
            _secondary.Margin = new Padding(0);
            buttons.Controls.Add(_primary);
            buttons.Controls.Add(_secondary);
            _footNote.Padding = new Padding(28, 0, 12, 0);
            _footNote.Font = Brand.Text(8.5f);
            _footer.Controls.Add(_footNote);
            _footer.Controls.Add(buttons);
            _footer.Paint += (s, e) => { using (var p = new Pen(Brand.Line)) e.Graphics.DrawLine(p, 0, 0, _footer.Width, 0); };
            _primary.Click += (s, e) => _primaryAction?.Invoke();
            _secondary.Click += (s, e) => _secondaryAction?.Invoke();
            AcceptButton = _primary;

            // 1. welcome
            _folder.Dock = DockStyle.Fill;
            _folder.Margin = new Padding(0, 4, 10, 0);
            _folder.Text = Installer.FindCorel() ?? "";
            _folder.TextChanged += (s, e) => FolderChanged();
            _browse.Padding = new Padding(12, 3, 12, 3);
            _browse.MinimumSize = new Size(90, 30);
            _browse.Margin = new Padding(0);
            _browse.Click += (s, e) =>
            {
                using (var d = new FolderBrowserDialog { Description = "Choose the CorelDRAW Graphics Suite folder (the one that holds Programs64)." })
                    if (d.ShowDialog(this) == DialogResult.OK) _folder.Text = d.SelectedPath;
            };
            var folderRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0) };
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            folderRow.Controls.Add(_folder, 0, 0);
            folderRow.Controls.Add(_browse, 1, 0);
            _workspace.Margin = new Padding(0, 0, 0, 6);
            _shortcut.Margin = new Padding(0, 0, 0, 16);
            _welcome = Page(
                Title("Welcome to DeepCarve"),
                Para("DeepCarve adds monument design, proofs and orders to CorelDRAW 2026. Register your copy to download it: " +
                     "the next page has a short form (first name, last name, company, phone and email). When it is sent, setup " +
                     "downloads the newest DeepCarve and installs it on this PC, with the DeepCarve Files program."),
                Small("No DeepCarve account or sign-in is needed. What you type goes to DeepCarve's form on HubSpot only; setup does not keep it."),
                Heading("CorelDRAW folder"), folderRow, _folderNote,
                Heading("Also add"), _workspace, _shortcut);

            // 2. the form
            _web.Visible = false;
            _formPage.Controls.Add(_web);
            _formPage.Controls.Add(_formStatus);
            _loadTimer.Tick += (s, e) => { _loadTimer.Stop(); EndForm(new Registration { Done = false, Message = FormFailedWords }); };

            // 3. download and install
            _progressPage = Page(_progressTitle, _progressLine, _bar, Heading("Details"), _log);
            // 4. done
            _donePage = Page(_doneTitle, _doneList, _doneNext);
            // 5. a problem
            _problemPage = Page(_problemTitle, _problemText);
            _problemText.ForeColor = Brand.Ink;

            // every page is in the window from the start (hidden), so Windows Forms scales them all with the display
            foreach (var page in new Control[] { _welcome, _formPage, _progressPage, _donePage, _problemPage })
            {
                page.Visible = false;
                _content.Controls.Add(page);
            }
            Controls.Add(_content);
            Controls.Add(_footer);
            Controls.Add(_stepBar);
            Controls.Add(_header);
            ResumeLayout(false);
            PerformLayout();
            ShowWelcome();
            ActiveControl = _primary;
        }

        // ---- the pages

        private static Label Title(string text) => new Label { Text = text, Font = Brand.Strong(15f), ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
        private static Label Heading(string text) => new Label { Text = text, Font = Brand.Strong(10f), ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 4, 0, 6) };
        private static Label Para(string text) => new Label { Text = text, ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
        private static Label Small(string text) => new Label { Text = text, ForeColor = Brand.Muted, AutoSize = true, Margin = new Padding(0, 0, 0, 18), Font = Brand.Text(9f) };

        /// <summary>One page: its rows from the top; the last row (a text box) takes what is left.</summary>
        private static TableLayoutPanel Page(params Control[] rows)
        {
            var page = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 12), BackColor = Color.White, RowCount = rows.Length };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            for (int i = 0; i < rows.Length; i++)
            {
                page.RowStyles.Add(rows[i] is TextBox ? new RowStyle(SizeType.Percent, 100f) : new RowStyle(SizeType.AutoSize));
                page.Controls.Add(rows[i], 0, i);
            }
            return page;
        }

        private void ShowPage(Control page, int step, bool stopped = false)
        {
            _content.SuspendLayout();
            foreach (Control c in _content.Controls) c.Visible = c == page;
            _content.ResumeLayout(true);
            _stepBar.Current = step;
            _stepBar.Stopped = stopped;
        }

        private void Buttons(string primary, Action onPrimary, string secondary, Action onSecondary, bool primaryEnabled = true)
        {
            _primary.Visible = primary != null;
            _primary.Text = primary ?? "";
            _primary.Enabled = primaryEnabled;
            _primaryAction = _picture ? null : onPrimary;
            _secondary.Visible = secondary != null;
            _secondary.Text = secondary ?? "";
            _secondaryAction = _picture ? null : onSecondary;
        }

        internal void ShowWelcome()
        {
            ShowPage(_welcome, 0);
            _footNote.Text = "Setup version " + Brand.Version + ". Nothing is downloaded before the form is sent.";
            Buttons("Register", () => StartFlow(), "Cancel", Close);
            FolderChanged();
        }

        private void FolderChanged()
        {
            var ok = Installer.IsCorel(Installer.Clean(_folder.Text));
            _folderNote.Text = ok ? "CorelDRAW 2026 is here. DeepCarve is installed into it."
                : _folder.Text.Trim().Length == 0 ? "CorelDRAW 2026 was not found in its usual place. Choose its folder with Browse."
                : "CorelDRAW 2026 was not found in that folder. It should hold Programs64\\CorelDRW.exe.";
            _folderNote.ForeColor = ok ? Brand.Muted : Brand.Bad;
            if (_welcome.Visible) _primary.Enabled = ok && !_busy;
        }

        /// <summary>The download (or the install), with its line and percent.</summary>
        internal void ShowProgress(string title, string line, int? percent, bool installing)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => ShowProgress(title, line, percent, installing))); return; }
            ShowPage(_progressPage, installing ? 2 : 1);
            _progressTitle.Text = title;
            _progressLine.Text = line;
            _bar.Style = percent == null ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
            if (percent != null) _bar.Value = Math.Max(0, Math.Min(100, percent.Value));
            _footNote.Text = installing ? "Windows asks for administrator rights to put DeepCarve into CorelDRAW's folder." : "The download is checked against its SHA-256 code before anything is installed.";
            Buttons(null, null, null, null);
        }

        internal void ShowDone(string version, System.Collections.Generic.IList<string> installed, bool noMlcFonts)
        {
            ShowPage(_donePage, 4);
            _doneTitle.Text = (version != null ? "DeepCarve " + version : "DeepCarve") + " is installed";
            _doneList.Text = "What is on this PC now:" + Environment.NewLine + Environment.NewLine +
                             string.Join(Environment.NewLine, System.Linq.Enumerable.Select(installed, l => "  •  " + l));
            _doneNext.Text = "Restart CorelDRAW: if it is open, close it and start it again. The DeepCarve Orders docker is under " +
                             "Window > Dockers > DeepCarve Orders" + (_workspace.Checked ? ", and the DeepCarve layout under Window > Workspace > DeepCarve." : ".") +
                             (noMlcFonts ? Environment.NewLine + Environment.NewLine + SetupForm.NoMlcFontsWords : "");
            _footNote.Text = "Thank you for registering DeepCarve.";
            Buttons("Close", Close, null, null);
        }

        internal void ShowProblem(string words, int step, string primary, Action again)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => ShowProblem(words, step, primary, again))); return; }
            ShowPage(_problemPage, step, true);
            _problemText.Text = words;
            _footNote.Text = "Setup version " + Brand.Version + ".";
            Buttons(primary, again, "Close", Close);
        }

        internal void Say(string line)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Say), line); return; }
            _log.AppendText((line ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine) + Environment.NewLine);
        }

        // ---- the flow: register, then the small setup's download and check, then the install

        private async void StartFlow()
        {
            if (_busy || _picture) return;
            if (!Installer.IsCorel(Installer.Clean(_folder.Text))) { ShowWelcome(); return; }
            _busy = true;
            try
            {
                var flow = new SetupFlow
                {
                    Http = WebSetup.Http,
                    Folder = WebSetup.DownloadFolder(),
                    Channel = WebSetup.Channel,
                    // registered once in this run: Try again after a failed download does not ask for the form again
                    Register = cancel => _registeredThisRun ? Task.FromResult(new Registration { Done = true }) : AskFormAsync(),
                    Source = WebSetup.Source,
                    Tell = (step, line) =>
                    {
                        if (step == SetupStep.Register || step == SetupStep.Ready) return;
                        ShowProgress(step == SetupStep.Verifying ? "Checking the download" : "Downloading DeepCarve", line + (step == SetupStep.Finding ? "…" : ""),
                                     step == SetupStep.Verifying ? 100 : 0, false);
                        Say(line + ".");
                    },
                    Percent = pc => ShowProgress("Downloading DeepCarve", "Downloading DeepCarve: " + pc + "%", pc, false)
                };
                var r = await flow.RunAsync(CancellationToken.None);
                if (IsDisposed) return;
                if (!r.Ok)
                {
                    Say(r.Message);
                    ShowProblem(r.Message, r.Step == SetupStep.Register ? 0 : 1, "Try again", StartFlow);
                    return;
                }
                Installer.Payload = r.Payload;
                Installer.DownloadFile = r.File;
                Installer.DownloadSha256 = r.Sha256;
                _version = r.Version;
                if (Installer.PayloadNote != null) Say(Installer.PayloadNote);
                Say("DeepCarve " + r.Version + " is downloaded and checked." + (r.Notes.Length > 0 ? " What's new: " + r.Notes : ""));
                _busy = false;
                await InstallAsync(false);
            }
            catch (Exception ex)
            {
                ShowProblem("Setup stopped. " + ex.Message, _stepBar.Current, "Try again", StartFlow);
            }
            finally { _busy = false; }
        }

        private async Task InstallAsync(bool anyway)
        {
            if (_busy || _picture) return;
            var corel = Installer.Clean(_folder.Text);
            // never closed by setup: the person closes them and presses Install
            if (Installer.CorelRunning()) { ShowProblem("CorelDRAW is running. Save your work and close it, then press Install. Setup never closes it for you.", 2, "Install", () => _ = InstallAsync(anyway)); return; }
            if (Installer.FilesRunning()) { ShowProblem("DeepCarve Files is running. Close it, then press Install. Setup never closes it for you.", 2, "Install", () => _ = InstallAsync(anyway)); return; }
            // a newer DeepCarve, or another build with the same number, is on this PC: said, and asked once (as the small setup)
            var has = InstalledBuild.Look(corel, Installer.Payload, _version);
            if (has.AskFirst && !anyway) { ShowProblem(has.Words, 2, "Install anyway", () => _ = InstallAsync(true)); return; }
            if (has.Words.Length > 0) Say(has.Words);
            _busy = true;
            try
            {
                ShowProgress("Installing DeepCarve " + _version, "Putting DeepCarve into CorelDRAW 2026. Windows asks for administrator rights.", null, true);
                try { Installer.CheckPayload(); }
                catch (Exception ex) { ShowProblem(ex.Message, 2, "Try again", () => _ = InstallAsync(anyway)); return; }
                var fonts = FontInstaller.CountInPayload();
                var choices = new InstallSteps.Choices { Workspace = _workspace.Checked, Shortcut = _shortcut.Checked, Fonts = fonts > 0 };
                _installing = true;     // the window stays open until the copy has reported back
                InstallSteps.Result result;
                try { result = await Task.Run(() => InstallSteps.Run(corel, choices, Say)); }
                finally { _installing = false; }
                if (result.Failed)
                    ShowProblem("Setup finished with a problem. " + string.Join(" ", System.Linq.Enumerable.Where(_log.Lines, l => l.StartsWith("Not installed") || l.Contains("were not") || l.Contains("was not"))).Trim() +
                                " Close what may be using DeepCarve's files, then press Try again.", 2, "Try again", () => _ = InstallAsync(true));
                else ShowDone(_version, result.Installed, fonts == 0);
            }
            finally { _busy = false; }
        }

        // ---- the form

        /// <summary>Shows the form and waits for HubSpot to say it went in (or for the form to fail to load). Window thread.</summary>
        private Task<Registration> AskFormAsync()
        {
            if (Installer.WebView2Version() == null) throw new InvalidOperationException(NoBrowserWords);
            return ShowForm(PageUrl);
        }

        /// <summary>The form page (or, for the screenshots only, the stand-in), until it ends. Window thread.</summary>
        internal Task<Registration> ShowForm(string url)
        {
            _form = new TaskCompletionSource<Registration>(TaskCreationOptions.RunContinuationsAsynchronously);
            ShowPage(_formPage, 0);
            _formStatus.Text = "Loading the registration form…";
            _footNote.Text = "Your details go to DeepCarve's form on HubSpot only.";
            // no button to press: the download starts by itself once HubSpot says the form was sent (owner: registration first)
            Buttons(null, null, "Cancel", Close);
            _pageUrl = url;
            LoadPage(url);
            return _form.Task;
        }

        /// <summary>The browser of the form page, for the screenshots (null until it is up).</summary>
        internal CoreWebView2 Browser => _web.CoreWebView2;
        internal WebView2 BrowserControl => _web;
        /// <summary>The browser's temp data folder (for the screenshots' check that no page file is in it).</summary>
        internal string DataFolder => _dataFolder;
        /// <summary>Each signal of the form page, as judged (for the screenshots' check of the page bridge).</summary>
        internal event Action<HubSpotForm.Signal> Signalled;

        private async void LoadPage(string url)
        {
            try
            {
                if (_web.CoreWebView2 == null)
                {
                    _dataFolder = Path.Combine(Path.GetTempPath(), "DeepCarveSetup-register-" + Guid.NewGuid().ToString("N"));
                    var env = await WebSetup.EnvironmentAsync(Path.Combine(_dataFolder, "browser"));
                    if (IsDisposed) return;
                    await _web.EnsureCoreWebView2Async(env);
                    if (IsDisposed) return;
                    var core = _web.CoreWebView2;
                    core.Settings.AreDevToolsEnabled = false;
                    core.Settings.IsStatusBarEnabled = false;
                    core.Settings.IsZoomControlEnabled = false;
                    core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                    core.Settings.IsGeneralAutofillEnabled = false;      // nothing typed is remembered by the browser
                    core.Settings.IsPasswordAutosaveEnabled = false;
                    // the form page on a white page, whatever the Windows colour mode (a dark scrollbar otherwise)
                    core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light;
                    // the pages come from memory (RegisterPage.For), never from a file: nothing on disk to swap
                    core.AddWebResourceRequestedFilter("https://" + Host + "/*", CoreWebView2WebResourceContext.All);
                    core.WebResourceRequested += (s, e) =>
                    {
                        var html = RegisterPage.For(e.Request.Uri, _picture);
                        e.Response = html == null
                            ? env.CreateWebResourceResponse(null, 404, "Not Found", "")
                            : env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)), 200, "OK",
                                                            "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
                    };
                    // only setup's own page in this window; a link in the form (a privacy note) opens in the person's browser
                    core.NavigationStarting += (s, e) =>
                    {
                        if (e.Uri == PageUrl || _picture && e.Uri == StandInUrl) return;
                        e.Cancel = true;
                    };
                    core.NewWindowRequested += (s, e) =>
                    {
                        e.Handled = true;
                        if (!_picture && Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
                            try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { /* no browser: nothing opens */ }
                    };
                    core.WebMessageReceived += (s, e) =>
                    {
                        // only from setup's own page in this window (never a page that got in some other way)
                        if (e.Source != _pageUrl) return;
                        string line;
                        try { line = e.TryGetWebMessageAsString(); } catch { return; }
                        OnSignal(_watch.Next(line));
                    };
                    core.ProcessFailed += (s, e) => EndForm(new Registration { Done = false, Message = FormFailedWords });
                }
                _web.Visible = true;
                _loadTimer.Interval = (int)LoadLimit.TotalMilliseconds;
                _loadTimer.Stop();
                _loadTimer.Start();
                _watch = new HubSpotForm.Watch();
                _web.CoreWebView2.Navigate(url);
            }
            catch (Exception ex)
            {
                EndForm(new Registration { Done = false, Message = "The registration form could not be opened. " + ex.Message + " Press Try again." });
            }
        }

        private void OnSignal(HubSpotForm.Signal signal)
        {
            if (signal == HubSpotForm.Signal.None) return;
            try { Signalled?.Invoke(signal); } catch { /* only a note for the screenshots */ }
            switch (signal)
            {
                case HubSpotForm.Signal.Ready:
                    _loadTimer.Stop();
                    _formStatus.Text = FormWords;
                    break;
                case HubSpotForm.Signal.Refused:
                    _formStatus.Text = RefusedWords;
                    break;
                case HubSpotForm.Signal.LoadFailed:
                    _loadTimer.Stop();
                    EndForm(new Registration { Done = false, Message = FormFailedWords });
                    break;
                case HubSpotForm.Signal.Submitted:
                    _loadTimer.Stop();
                    _registeredThisRun = !_picture;
                    _formStatus.Text = "Thank you, the form is sent. Starting the download…";
                    _formStatus.ForeColor = Brand.Good;
                    _stepBar.Current = 1;
                    EndForm(new Registration { Done = true });
                    break;
            }
        }

        private void EndForm(Registration r)
        {
            _loadTimer.Stop();
            _form?.TrySetResult(r);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // never closed half way through the install (Windows' own shutdown still closes it)
            if (_installing && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // after Windows Forms scaled the window: the status line under the form, once (a docked label is scaled twice otherwise)
            _formStatus.Height = (int)Math.Round(StatusHeight * Brand.Scale(this));
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _loadTimer.Stop();
            _form?.TrySetResult(null);
            try { _web.Dispose(); } catch { /* best effort */ }
            // the browser's data folder (HubSpot's cookies, nothing of setup's own): taken out once the browser has let go
            var folder = _dataFolder;
            if (folder != null)
                Task.Run(async () =>
                {
                    for (int i = 0; i < 10 && Directory.Exists(folder); i++)
                    {
                        try { Directory.Delete(folder, true); } catch { await Task.Delay(300).ConfigureAwait(false); }
                    }
                }).Wait(3500);
            base.OnFormClosed(e);
        }
    }

    /// <summary>The pages the registration form shows (RegisterForm serves them from memory; never written to disk).</summary>
    internal static class RegisterPage
    {
        /// <summary>The page for an address of setup's own host: the real page, and the stand-in only in picture mode
        /// (the screenshots). Anything else is null (not found).</summary>
        internal static string For(string uri, bool picture)
        {
            if (uri == RegisterForm.PageUrl) return Real();
            if (picture && uri == RegisterForm.StandInUrl) return StandIn();
            return null;
        }

        /// <summary>
        /// What the page tells setup, and nothing more: the name of a HubSpot form event with the form id, a legacy
        /// hsFormCallback message's name with its form id and sender, or that the form script did not load. Never the
        /// fields (a legacy "sent" message carries what was typed: it is not passed on). Listeners are in place before the
        /// embed script runs, as HubSpot's docs ask. A script that did not load is told with its address (no query), and
        /// HubSpotForm.Judge counts only HubSpot's embed script (reCAPTCHA's google.com script may fail and fall back).
        /// </summary>
        internal const string Bridge = @"<script>
(function () {
  function post(line) { try { window.chrome.webview.postMessage(line); } catch (e) { } }
  function clean(v) { return String(v == null ? '' : v).replace(/[|\r\n]/g, '').slice(0, 200); }
  ['hs-form-event:on-ready', 'hs-form-event:on-submission:success', 'hs-form-event:on-submission:failed'].forEach(function (name) {
    window.addEventListener(name, function (e) { var d = (e && e.detail) || {}; post('event|' + name + '|' + clean(d.formId)); }, true);
  });
  window.addEventListener('message', function (e) {
    var d = e && e.data;
    if (!d || typeof d !== 'object' || d.type !== 'hsFormCallback') return;
    post('message|' + clean(e.origin) + '|' + clean(d.eventName) + '|' + clean(d.id));
  });
  window.addEventListener('error', function (e) { var t = e && e.target; if (t && t.tagName === 'SCRIPT') post('load-failed|script|' + clean(String(t.src || '').split(/[?#]/)[0])); }, true);
  if (navigator.onLine === false) post('load-failed|offline');
})();
</script>";

        private const string Style = @"<style>
  :root { color-scheme: light; }
  html, body { margin: 0; background: #ffffff; color: #111827; font-family: 'Segoe UI', system-ui, sans-serif; font-size: 15px; }
  main { max-width: 640px; margin: 0 auto; padding: 6px 28px 20px; }
</style>";

        /// <summary>The real page: the owner's HubSpot snippet, unchanged, and nothing above it (owner, 2026-12-11, after a
        /// review: the line under the form already says what to do, so all the room is HubSpot's form and its Submit).</summary>
        internal static string Real() =>
            "<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\" />\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />\n" +
            "<meta name=\"color-scheme\" content=\"light\" />\n<title>Register DeepCarve</title>\n" + Style + "\n" + Bridge + "\n</head>\n<body>\n<main>\n" +
            HubSpotForm.Snippet + "\n</main>\n</body>\n</html>\n";

        /// <summary>The stand-in for the screenshots: HubSpot's fields as plain inputs, raising HubSpot's own events on a
        /// frame element of the same form id. Sends nothing anywhere.</summary>
        internal static string StandIn() =>
            "<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\" />\n<title>Register DeepCarve (stand-in)</title>\n" + Style + @"
<style>
  .note { background: #fbf0dc; color: #9a5b00; font-size: 12px; padding: 6px 10px; border-radius: 6px; margin: 0 0 14px; }
  label { display: block; font-size: 13.5px; margin: 0 0 4px; }
  label b { color: #b91c1c; font-weight: 400; }
  input { box-sizing: border-box; width: 100%; padding: 9px 10px; margin: 0 0 12px; border: 1px solid #cbd2dc; border-radius: 4px; font: inherit; }
  .two { display: flex; gap: 14px; } .two > div { flex: 1; }
  button { background: #173C79; color: #fff; border: 0; border-radius: 6px; padding: 10px 26px; font: 600 15px 'Segoe UI', sans-serif; cursor: pointer; }
</style>
" + Bridge + "\n</head>\n<body>\n<main>\n" +
            "<p class=\"note\">Stand-in for the HubSpot form, for the setup's screenshots and tests only. Nothing is sent.</p>\n" +
            "<div class=\"hs-form-frame\" data-region=\"na2\" data-form-id=\"" + HubSpotForm.FormId + "\" data-portal-id=\"" + HubSpotForm.PortalId + "\">\n" +
            "<form id=\"f\" novalidate>\n<div class=\"two\"><div><label>First name <b>*</b></label><input name=\"firstname\" required></div>" +
            "<div><label>Last name <b>*</b></label><input name=\"lastname\" required></div></div>\n" +
            "<label>Company name</label><input name=\"company\">\n<label>Phone number</label><input name=\"phone\">\n" +
            "<label>Email <b>*</b></label><input name=\"email\" type=\"email\" required>\n<button type=\"submit\">Submit</button>\n</form>\n</div>\n" + @"<script>
(function () {
  var frame = document.querySelector('.hs-form-frame');
  function raise(name, formId) { frame.dispatchEvent(new CustomEvent(name, { bubbles: true, cancelable: true, detail: { formId: formId, instanceId: 'stand-in' } })); }
  window.standIn = { raise: raise, formId: frame.getAttribute('data-form-id') };
  document.getElementById('f').addEventListener('submit', function (e) {
    e.preventDefault();
    raise('hs-form-event:on-submission:success', window.standIn.formId);
  });
  setTimeout(function () { raise('hs-form-event:on-ready', window.standIn.formId); }, 50);
})();
</script>
</main>
</body>
</html>
";
    }
}
