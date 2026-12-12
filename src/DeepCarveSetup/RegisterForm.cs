using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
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
    /// version that is branded and collects emails and does not require a log in"; dist\DeepCarveSetup-Trial-Register.exe, built
    /// by tools\make-setup.ps1 -Register). The order (owner, 2026-12-11: "Remove the also add, and the heads up about the
    /// form, and move the form to be the second thing that opens this animation is first"; RegisterSteps in SetupFlow.cs):
    ///   1. the owner's intro animation (Intro\intro.html, 6 s, no sound), filling the window without the header and the
    ///      step bar; then it holds on its last frame and Get started can be pressed (or Enter). Without WebView2: a still
    ///      welcome (the logo and "Welcome. Let's get you set up.") with Get started;
    ///   (only when CorelDRAW 2026 was not found in its usual place: "Where is CorelDRAW?", the folder box and Browse;)
    ///   2. the owner's HubSpot form, unchanged (HubSpotForm.Snippet), in a browser inside this window, on a page of its own
    ///      that setup serves from memory at https://setup.deepcarve.example (so HubSpot's embed script runs as on a web
    ///      page). No page file is written to disk (owner, 2026-12-11, after a review: a page file in the temp folder could
    ///      be swapped for one that says "sent" without HubSpot). The person types first name, last name, company, phone
    ///      and email into HubSpot's own form; HubSpot keeps the contact. The page passes the name of HubSpot's events, the
    ///      form id and who sent them, judged by HubSpotForm.Judge; in the Trial edition also, once the form is sent, those
    ///      five fields for the phone check (kept in memory, never logged or written, sent only to deepcarve.design);
    ///   2b. Trial edition (RegisterTrial.cs): the phone check, a code by text message, then this computer's trial
    ///      key from deepcarve.design. No key: the help screen with DeepCarve's phone and email, and nothing downloads;
    ///   3. when HubSpot reports the form as sent, the download starts by itself: the same flow, download, SHA-256 check
    ///      and install as the small setup (src\Shared\SetupFlow.cs with Register in place of the sign-in; InstallSteps.cs),
    ///      always with the DeepCarve workspace and the DeepCarve Files shortcuts (no "Also add" ticks any more);
    ///   4. what was installed, and "restart CorelDRAW".
    /// No internet, or the form does not load: plain words and Try again. Nothing is downloaded or installed before HubSpot
    /// says the form went in (and, in the Trial edition, the trial key was given); there is no way around the form (owner:
    /// registration first). Nothing is stored on this PC about the registration (no "registered" mark either) except, in
    /// the Trial edition, the trial key and its signed answer after the install (Documents\DeepCarve\License). The browser's data folder is a new temp folder each run,
    /// deleted when setup closes.
    /// </summary>
    internal sealed partial class RegisterForm : Form
    {
        internal const string Host = "setup.deepcarve.example";
        internal const string PageUrl = "https://" + Host + "/register.html";
        /// <summary>The intro animation (Intro\intro.html), served from memory like the form page.</summary>
        internal const string IntroUrl = "https://" + Host + "/intro.html";
        /// <summary>The stand-in page, only ever loaded by the screenshots (Screenshots.cs): HubSpot's own fields as plain
        /// inputs, raising the same events. Served only to a window in picture mode (RegisterPage.For), never by setup
        /// itself, so it can't be a way around the real form.</summary>
        internal const string StandInUrl = "https://" + Host + "/stand-in.html";

        internal const string FormFailedWords =
            "The registration form could not be loaded. Check the internet connection, then press Try again. Nothing was downloaded.";
        internal const string NoBrowserWords =
            "The Microsoft WebView2 runtime was not found on this PC. The registration form needs it, and so does DeepCarve itself. " +
            "Install the \"Evergreen\" WebView2 runtime from Microsoft (developer.microsoft.com/microsoft-edge/webview2), then start setup again. Nothing was downloaded.";
        internal const string RefusedWords =
            "The form was not sent. Check the fields the form marks, then send it again.";
        internal const string WelcomeWords = "Welcome. Let’s get you set up.";
        /// <summary>How long the form may take to show before setup says it could not be loaded.</summary>
        internal static TimeSpan LoadLimit = TimeSpan.FromSeconds(30);
        /// <summary>Get started can be pressed this long after the animation opened even when its page never said it ended
        /// (the animation itself is 6 s).</summary>
        internal static TimeSpan IntroLimit = TimeSpan.FromSeconds(10);
        /// <summary>The film's ground colour, around the animation and behind the still welcome.</summary>
        internal static readonly Color Ground = Color.FromArgb(0xF0, 0xF7, 0xFF);

        private readonly bool _picture;                 // made by Screenshots.cs: no flow, no download, no install
        private readonly BrandHeader _header = new BrandHeader("Registration setup");
        private readonly StepBar _stepBar = new StepBar(RegisterSteps.Bar);
        private readonly Panel _content = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        private readonly Panel _footer = new Panel { Dock = DockStyle.Bottom, Height = 68, BackColor = Color.White };
        private readonly Label _footNote = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Brand.Muted };
        private readonly BrandButton _primary = new BrandButton("Get started", true);
        private readonly BrandButton _secondary = new BrandButton("Cancel", false);

        // the animation (in the browser of the form page) and, without WebView2, the still welcome
        private readonly IntroStill _still = new IntroStill { Dock = DockStyle.Fill };
        private readonly System.Windows.Forms.Timer _introTimer = new System.Windows.Forms.Timer();
        private bool _introEnded;

        // "Where is CorelDRAW?" (only when it was not found)
        private readonly TableLayoutPanel _folderPage;
        private readonly TextBox _folder = new TextBox();
        private readonly BrandButton _browse = new BrandButton("Browse…", false);
        private readonly Label _folderNote = new Label { AutoSize = true, ForeColor = Brand.Muted, Margin = new Padding(0, 4, 0, 16) };

        // the form
        private readonly Panel _formPage = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        private readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
        private readonly Label _formStatus = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = StatusHeight, Padding = new Padding(28, 2, 28, 2), ForeColor = Brand.Muted, BackColor = Brand.Soft, TextAlign = ContentAlignment.MiddleLeft };
        private const int StatusHeight = 64;   // two lines (a refused form's words); shown only while loading, refused or sent
        private TaskCompletionSource<Registration> _form;
        private string _pageUrl;
        private string _dataFolder;
        private StartOnce<CoreWebView2> _browser;
        private CoreWebView2Environment _env;
        private readonly List<string> _dataFolders = new List<string>();
        private HubSpotForm.Watch _watch = new HubSpotForm.Watch();   // one per page load: after "ready", a late "could not load" is dropped
        private readonly System.Windows.Forms.Timer _loadTimer = new System.Windows.Forms.Timer();

        // download, install, done, problem
        private readonly TableLayoutPanel _progressPage, _donePage, _problemPage;
        private readonly Label _progressTitle = Title(""), _progressLine = Para(""), _doneTitle = Title(""), _doneList = Para(""), _doneNext = Para("");
        private readonly Label _problemTitle = Title("Setup stopped"), _problemText = Para("");
        private readonly ProgressBar _bar = new ProgressBar { Dock = DockStyle.Fill, Height = 12, Minimum = 0, Maximum = 100, Margin = new Padding(0, 6, 0, 18) };
        private readonly TextBox _log = new TextBox { Multiline = true, ReadOnly = true, TabStop = false, ScrollBars = ScrollBars.Vertical, BackColor = Brand.Soft, BorderStyle = BorderStyle.FixedSingle, Dock = DockStyle.Fill };

        private bool _busy, _formSent, _installing;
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

            // 1. the animation: in the form page's browser, without the status line; the still welcome without WebView2
            _introTimer.Tick += (s, e) => { _introTimer.Stop(); IntroEnded(); };
            _web.DefaultBackgroundColor = Ground;

            // "Where is CorelDRAW?": CorelDRAW is looked for in its usual place, as before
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
            _folderPage = Page(
                Title("Where is CorelDRAW?"),
                Para("DeepCarve goes into CorelDRAW 2026, and setup did not find it in its usual place. Choose the CorelDRAW " +
                     "Graphics Suite folder, the one that holds Programs64."),
                Heading("CorelDRAW folder"), folderRow, _folderNote);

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
            var pages = new List<Control> { _still, _folderPage, _formPage, _progressPage, _donePage, _problemPage };
#if DEEPCARVE_TRIAL
            pages.AddRange(MakeTrialPages());   // the phone check and the help screen (RegisterTrial.cs)
#endif
            foreach (var page in pages)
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
            // the animation's screen at once (its page opens when the window is shown)
            Showing = RegisterScreen.Intro;
            _formStatus.Visible = false;
            ShowPage(_formPage, RegisterSteps.BarStep(RegisterScreen.Intro));
            _footNote.Text = "Setup version " + Brand.Version + ".";
            Buttons("Get started", GetStarted, "Cancel", Close, primaryEnabled: false);
        }

        // ---- the pages

        private static Label Title(string text) => new Label { Text = text, Font = Brand.Strong(15f), ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
        private static Label Heading(string text) => new Label { Text = text, Font = Brand.Strong(10f), ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 4, 0, 6) };
        private static Label Para(string text) => new Label { Text = text, ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };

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

        /// <summary>The screen shown now (for the screenshots' checks).</summary>
        internal RegisterScreen Showing { get; private set; }

        /// <summary>One page; <paramref name="step"/> -1: no header and no step bar (the animation fills the window).</summary>
        private void ShowPage(Control page, int step, bool stopped = false)
        {
            SuspendLayout();
            _content.SuspendLayout();
            foreach (Control c in _content.Controls) c.Visible = c == page;
            _header.Visible = _stepBar.Visible = step >= 0;
            _content.ResumeLayout(true);
            ResumeLayout(true);
            if (step >= 0) _stepBar.Current = step;
            _stepBar.Stopped = stopped;
            if (Showing != RegisterScreen.Intro) _introTimer.Stop();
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

        /// <summary>The footer's main button as it is now (for the screenshots' checks), and a press of it (a disabled button
        /// does nothing, as for a person).</summary>
        internal string PrimaryText => _primary.Visible ? _primary.Text : null;
        internal bool PrimaryEnabled => _primary.Visible && _primary.Enabled;
        internal void PressPrimary() => _primary.PerformClick();
        /// <summary>The line under the form is shown (only while it loads, when it was refused and when it was sent).</summary>
        internal bool FormStatusShown => _formStatus.Visible;
        /// <summary>The CorelDRAW folder (the screenshots empty it to show "Where is CorelDRAW?").</summary>
        internal string CorelFolder { get => _folder.Text; set => _folder.Text = value ?? ""; }
        /// <summary>The steps the flow reported in this window, in order (for the screenshots' check that nothing is looked
        /// for or downloaded before the form is sent).</summary>
        internal readonly List<SetupStep> StepsSeen = new List<SetupStep>();

        private bool CorelFound => Installer.IsCorel(Installer.Clean(_folder.Text));

        /// <summary>The animation, from its start; Get started waits for its end.</summary>
        internal void ShowIntro()
        {
            Showing = RegisterScreen.Intro;
            _introEnded = false;
            _formStatus.Visible = false;
            _web.DefaultBackgroundColor = Ground;
            ShowPage(_formPage, RegisterSteps.BarStep(RegisterScreen.Intro));
            _footNote.Text = "Setup version " + Brand.Version + ".";
            Buttons("Get started", GetStarted, "Cancel", Close, primaryEnabled: false);
            _introTimer.Stop();
            _introTimer.Interval = (int)IntroLimit.TotalMilliseconds;
            _introTimer.Start();
            OpenIntro();
        }

        /// <summary>The still welcome (no WebView2 on this PC, or the animation's page could not open): the logo and the
        /// welcome line, Get started at once.</summary>
        internal void ShowIntroStill()
        {
            if (InvokeRequired) { BeginInvoke(new Action(ShowIntroStill)); return; }
            Showing = RegisterScreen.Intro;
            _introTimer.Stop();
            _introEnded = true;
            ShowPage(_still, RegisterSteps.BarStep(RegisterScreen.Intro));
            _footNote.Text = "Setup version " + Brand.Version + ".";
            Buttons("Get started", GetStarted, "Cancel", Close);
            ActiveControl = _primary;
        }

        private async void OpenIntro()
        {
            try
            {
                if (Installer.WebView2Version() == null || RegisterPage.Intro() == null) { ShowIntroStill(); return; }
                var core = await BrowserAsync();
                if (IsDisposed || Showing != RegisterScreen.Intro || _still.Visible) return;
                _web.Visible = true;
                core.Navigate(IntroUrl);
            }
            catch
            {
                if (!IsDisposed && Showing == RegisterScreen.Intro) ShowIntroStill();
            }
        }

        /// <summary>The animation ended (its page said so, or it took too long): it holds on its last frame, Get started
        /// can be pressed.</summary>
        private void IntroEnded()
        {
            if (IsDisposed || Showing != RegisterScreen.Intro || _introEnded) return;
            _introEnded = true;
            _introTimer.Stop();
            _primary.Enabled = true;
            if (!_web.ContainsFocus) ActiveControl = _primary;
        }

        /// <summary>Get started: the form, or first "Where is CorelDRAW?" when CorelDRAW was not found.</summary>
        private void GetStarted()
        {
            if (_busy || _picture || Showing != RegisterScreen.Intro || !_introEnded) return;
            if (RegisterSteps.Next(RegisterScreen.Intro, CorelFound) == RegisterScreen.CorelFolder) ShowCorelFolder();
            else StartFlow();
        }

        /// <summary>"Where is CorelDRAW?": the folder box and Browse; Continue once it is a CorelDRAW 2026 folder.</summary>
        internal void ShowCorelFolder()
        {
            Showing = RegisterScreen.CorelFolder;
            ShowPage(_folderPage, RegisterSteps.BarStep(RegisterScreen.CorelFolder));
            _footNote.Text = "Setup version " + Brand.Version + ".";
            Buttons("Continue", StartFlow, "Cancel", Close);
            FolderChanged();
        }

        private void FolderChanged()
        {
            var ok = CorelFound;
            _folderNote.Text = ok ? "CorelDRAW 2026 is here. DeepCarve is installed into it."
                : _folder.Text.Trim().Length == 0 ? "CorelDRAW 2026 was not found in its usual place. Choose its folder with Browse."
                : "CorelDRAW 2026 was not found in that folder. It should hold Programs64\\CorelDRW.exe.";
            _folderNote.ForeColor = ok ? Brand.Muted : Brand.Bad;
            if (_folderPage.Visible) _primary.Enabled = ok && !_busy;
        }

        /// <summary>The download (or the install), with its line and percent.</summary>
        internal void ShowProgress(string title, string line, int? percent, bool installing)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => ShowProgress(title, line, percent, installing))); return; }
            Showing = installing ? RegisterScreen.Install : RegisterScreen.Download;
            ShowPage(_progressPage, RegisterSteps.BarStep(Showing));
            _progressTitle.Text = title;
            _progressLine.Text = line;
            _bar.Style = percent == null ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
            if (percent != null) _bar.Value = Math.Max(0, Math.Min(100, percent.Value));
            _footNote.Text = installing ? "Windows asks for administrator rights to put DeepCarve into CorelDRAW's folder." : "The download is checked against its SHA-256 code before anything is installed.";
            Buttons(null, null, null, null);
        }

        internal void ShowDone(string version, IList<string> installed, bool noMlcFonts, string extra = "")
        {
            Showing = RegisterScreen.Done;
            ShowPage(_donePage, RegisterSteps.BarStep(RegisterScreen.Done));
            _doneTitle.Text = (version != null ? "DeepCarve " + version : "DeepCarve") + " is installed";
            _doneList.Text = "What is on this PC now:" + Environment.NewLine + Environment.NewLine +
                             string.Join(Environment.NewLine, System.Linq.Enumerable.Select(installed, l => "  •  " + l));
            _doneNext.Text = "Restart CorelDRAW: if it is open, close it and start it again. The DeepCarve Orders docker is under " +
                             "Window > Dockers > DeepCarve Orders" + (RegisterSteps.AddWorkspace ? ", and the DeepCarve layout under Window > Workspace > DeepCarve." : ".") +
                             (noMlcFonts ? Environment.NewLine + Environment.NewLine + SetupForm.NoMlcFontsWords : "") + (extra ?? "");
            _footNote.Text = "Thank you for registering DeepCarve.";
            Buttons("Close", Close, null, null);
        }

        internal void ShowProblem(string words, int step, string primary, Action again)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => ShowProblem(words, step, primary, again))); return; }
            Showing = RegisterScreen.Problem;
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

        /// <summary>What the registration setup installs besides the add-on: always the workspace and the DeepCarve Files
        /// shortcuts (owner, 2026-12-11: the "Also add" ticks are gone), and the fonts when the download carries them.</summary>
        internal static InstallSteps.Choices InstallPlan(bool fonts) =>
            new InstallSteps.Choices { Workspace = RegisterSteps.AddWorkspace, Shortcut = RegisterSteps.AddShortcuts, Fonts = fonts };

        // ---- the flow: register, then the small setup's download and check, then the install

        private async void StartFlow()
        {
            if (_busy || _picture) return;
            if (!CorelFound) { ShowCorelFolder(); return; }
            _busy = true;
            try
            {
                var flow = new SetupFlow
                {
                    Http = WebSetup.Http,
                    Folder = WebSetup.DownloadFolder(),
                    Channel = WebSetup.Channel,
                    // the form sent once in this run: Try again after a failed download does not ask for it again
                    Register = cancel => RegisterAsync(),
#if DEEPCARVE_TRIAL
                    // the Trial registration downloads only the link deepcarve.design gives with the key (RegisterTrial.cs)
                    Source = () => null,
#else
                    Source = WebSetup.Source,
#endif
                    Tell = (step, line) =>
                    {
                        StepsSeen.Add(step);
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
#if DEEPCARVE_TRIAL
                    // no trial key for this computer: nothing was downloaded; DeepCarve's phone and email (RegisterTrial.cs)
                    if (r.NeedsHelp) { ShowHelp(r.Message); return; }
#endif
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
                if (!IsDisposed) ShowProblem("Setup stopped. " + ex.Message, _stepBar.Current, "Try again", StartFlow);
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
                var choices = InstallPlan(fonts > 0);
                _installing = true;     // the window stays open until the copy has reported back
                InstallSteps.Result result;
                try { result = await Task.Run(() => InstallSteps.Run(corel, choices, Say)); }
                finally { _installing = false; }
                if (result.Failed)
                    ShowProblem("Setup finished with a problem. " + string.Join(" ", System.Linq.Enumerable.Where(_log.Lines, l => l.StartsWith("Not installed") || l.Contains("were not") || l.Contains("was not"))).Trim() +
                                " Close what may be using DeepCarve's files, then press Try again.", 2, "Try again", () => _ = InstallAsync(true));
                else
                {
                    var extra = "";
#if DEEPCARVE_TRIAL
                    extra = KeepTrialKey();   // the trial key where the add-on reads it (RegisterTrial.cs)
#endif
                    ShowDone(_version, result.Installed, fonts == 0, extra);
                }
            }
            finally { _busy = false; }
        }

        // ---- the form

        /// <summary>The registration: the form (once per run), then in the Trial edition the phone check that gets this
        /// computer its trial key (RegisterTrial.cs). Window thread.</summary>
        private async Task<Registration> RegisterAsync()
        {
            if (!_formSent)
            {
                var form = await AskFormAsync();
                if (form == null || !form.Done) return form;
            }
#if DEEPCARVE_TRIAL
            return await AskPhoneAsync();
#else
            return new Registration { Done = true };
#endif
        }

        /// <summary>Shows the form and waits for HubSpot to say it went in (or for the form to fail to load). Window thread.</summary>
        private Task<Registration> AskFormAsync()
        {
            if (Installer.WebView2Version() == null) throw new InvalidOperationException(NoBrowserWords);
            return ShowForm(PageUrl);
        }

        /// <summary>The form page (or, for the screenshots only, the stand-in), until it ends. Window thread. Nothing is
        /// said above or under the form once it is ready (owner, 2026-12-11: no heads up about the form): the line under it
        /// shows only while it loads, when HubSpot refused it and when it was sent.</summary>
        internal Task<Registration> ShowForm(string url)
        {
            _form = new TaskCompletionSource<Registration>(TaskCreationOptions.RunContinuationsAsynchronously);
            Showing = RegisterScreen.Form;
            _web.DefaultBackgroundColor = Color.White;
            _formStatus.Text = "Loading the registration form…";
            _formStatus.ForeColor = Brand.Muted;
            _formStatus.Visible = true;
            ShowPage(_formPage, RegisterSteps.BarStep(RegisterScreen.Form));
            _footNote.Text = "";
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

        /// <summary>The browser of the animation and the form, made once and shared (its data folder a new temp folder).
        /// A start that failed is not kept: the next page (Try again on the form) starts it again, as before the animation
        /// (review, 2026-12-11). Window thread.</summary>
        private Task<CoreWebView2> BrowserAsync() => (_browser ?? (_browser = new StartOnce<CoreWebView2>(MakeBrowserAsync))).Get();

        private async Task<CoreWebView2> MakeBrowserAsync()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(RegisterForm));
            // WebView2 starts again after a failed start (EnsureCoreWebView2Async, its remarks), on a new environment and a
            // new temp folder each try, as the form did before; every folder is taken out when the window closes
            if (_web.CoreWebView2 == null)
            {
                _dataFolder = Path.Combine(Path.GetTempPath(), "DeepCarveSetup-register-" + Guid.NewGuid().ToString("N"));
                _dataFolders.Add(_dataFolder);
                _env = await WebSetup.EnvironmentAsync(Path.Combine(_dataFolder, "browser"));
                if (IsDisposed) throw new ObjectDisposedException(nameof(RegisterForm));
                await _web.EnsureCoreWebView2Async(_env);
                if (IsDisposed) throw new ObjectDisposedException(nameof(RegisterForm));
            }
            var core = _web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;      // nothing typed is remembered by the browser
            core.Settings.IsPasswordAutosaveEnabled = false;
            // the form page on a white page, whatever the Windows colour mode (a dark scrollbar otherwise)
            core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light;
            // the handlers are methods, taken off before they are put on, so a start made again never doubles them
            core.WebResourceRequested -= OnPageRequested;
            core.NavigationStarting -= OnNavigationStarting;
            core.NavigationCompleted -= OnNavigationCompleted;
            core.NewWindowRequested -= OnNewWindowRequested;
            core.WebMessageReceived -= OnWebMessage;
            core.ProcessFailed -= OnProcessFailed;
            // the pages come from memory (RegisterPage.For), never from a file: nothing on disk to swap
            try { core.RemoveWebResourceRequestedFilter("https://" + Host + "/*", CoreWebView2WebResourceContext.All); } catch { /* not there yet */ }
            core.AddWebResourceRequestedFilter("https://" + Host + "/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnPageRequested;
            core.NavigationStarting += OnNavigationStarting;
            core.NavigationCompleted += OnNavigationCompleted;
            core.NewWindowRequested += OnNewWindowRequested;
            core.WebMessageReceived += OnWebMessage;
            core.ProcessFailed += OnProcessFailed;
            return core;
        }

        private void OnPageRequested(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            var env = _env ?? ((CoreWebView2)sender).Environment;
            var html = RegisterPage.For(e.Request.Uri, _picture);
            e.Response = html == null
                ? env.CreateWebResourceResponse(null, 404, "Not Found", "")
                : env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)), 200, "OK",
                                                "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        }

        // only setup's own pages in this window; a link in the form (a privacy note) opens in the person's browser
        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (e.Uri == PageUrl || e.Uri == IntroUrl || _picture && e.Uri == StandInUrl) return;
            e.Cancel = true;
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            // the animation's page did not open: the still welcome
            if (!e.IsSuccess && Showing == RegisterScreen.Intro && !_introEnded && ((CoreWebView2)sender).Source == IntroUrl) ShowIntroStill();
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            if (!_picture && Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
                try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { /* no browser: nothing opens */ }
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string line;
            try { line = e.TryGetWebMessageAsString(); } catch { return; }
            // the animation's page says only that it ended, and Enter (never anything about the form)
            if (e.Source == IntroUrl) { OnIntro(line); return; }
            // only from setup's own form page in this window (never a page that got in some other way)
            if (e.Source != _pageUrl) return;
#if DEEPCARVE_TRIAL
            // the five fields of the sent form, for the phone check (kept in memory only; RegisterTrial.cs)
            if (line != null && line.StartsWith("fields|", StringComparison.Ordinal)) { OnFields(line.Substring(7)); return; }
#endif
            OnSignal(_watch.Next(line));
        }

        private void OnProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            if (Showing == RegisterScreen.Intro) ShowIntroStill();
            EndForm(new Registration { Done = false, Message = FormFailedWords });
        }

        private async void LoadPage(string url)
        {
            try
            {
                var core = await BrowserAsync();
                if (IsDisposed || Showing != RegisterScreen.Form || _pageUrl != url) return;
                _web.Visible = true;
                _loadTimer.Interval = (int)LoadLimit.TotalMilliseconds;
                _loadTimer.Stop();
                _loadTimer.Start();
                _watch = new HubSpotForm.Watch();
                core.Navigate(url);
            }
            catch (Exception ex)
            {
                EndForm(new Registration { Done = false, Message = "The registration form could not be opened. " + ex.Message + " Press Try again." });
            }
        }

        private void OnIntro(string line)
        {
            if (Showing != RegisterScreen.Intro) return;
            if (line == "intro|end") IntroEnded();
            else if (line == "intro|start" && _introEnded) _primaryAction?.Invoke();
        }

        private void OnSignal(HubSpotForm.Signal signal)
        {
            if (signal == HubSpotForm.Signal.None) return;
            try { Signalled?.Invoke(signal); } catch { /* only a note for the screenshots */ }
            switch (signal)
            {
                case HubSpotForm.Signal.Ready:
                    _loadTimer.Stop();
                    _formStatus.Visible = false;     // all the room is HubSpot's form and its Submit
                    break;
                case HubSpotForm.Signal.Refused:
                    _formStatus.Text = RefusedWords;
                    _formStatus.ForeColor = Brand.Bad;
                    _formStatus.Visible = true;
                    break;
                case HubSpotForm.Signal.LoadFailed:
                    _loadTimer.Stop();
                    EndForm(new Registration { Done = false, Message = FormFailedWords });
                    break;
                case HubSpotForm.Signal.Submitted:
                    _loadTimer.Stop();
                    _formSent = !_picture;
                    _formStatus.Text = "Thank you, the form is sent. Starting the download…";
                    _formStatus.ForeColor = Brand.Good;
                    _formStatus.Visible = true;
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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // the animation starts once the window is on screen (not while it is still being made)
            if (Showing == RegisterScreen.Intro && !_still.Visible && !_introEnded) ShowIntro();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _loadTimer.Stop();
            _introTimer.Stop();
            _form?.TrySetResult(null);
            try { _web.Dispose(); } catch { /* best effort */ }
            // the browser's data folders (HubSpot's cookies, nothing of setup's own; one per start of the browser): taken
            // out once the browser has let go
            var folders = _dataFolders.ToArray();
            if (folders.Length > 0)
                Task.Run(async () =>
                {
                    for (int i = 0; i < 10 && Array.Exists(folders, Directory.Exists); i++)
                    {
                        foreach (var folder in folders)
                            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { /* still in use */ }
                        if (Array.Exists(folders, Directory.Exists)) await Task.Delay(300).ConfigureAwait(false);
                    }
                }).Wait(3500);
            base.OnFormClosed(e);
        }
    }

    /// <summary>The still welcome of the registration setup (no WebView2 on this PC): the last frame of the owner's
    /// animation without its waves, drawn: the DeepCarve wave mark, the word DeepCarve and "Welcome. Let's get you set
    /// up." with its sky-blue rule, on the film's ground colour, at the film's places (1920x1080 scaled to fill, see Fit).</summary>
    internal sealed class IntroStill : Control
    {
        private static readonly Color Main = Color.FromArgb(0x01, 0x54, 0xA7), Second = Color.FromArgb(0x0B, 0x3B, 0x6F), Accent = Color.FromArgb(0x06, 0xC0, 0xFE);

        public IntroStill()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = RegisterForm.Ground;
            TabStop = false;
            AccessibleName = "DeepCarve. " + RegisterForm.WelcomeWords;
        }

        /// <summary>The scale of the film's 1920x1080 stage in a w x h window, the same rule as intro.html's fitScale: it
        /// fills the window (the stage's sides cut off), but never so far that the middle 800x840, where all the art is,
        /// does not fit (review, 2026-12-11: letterboxed, the film filled only about half of setup's tall window).</summary>
        internal static float Fit(float w, float h) => Math.Min(Math.Max(w / 1920f, h / 1080f), Math.Min(w / 800f, h / 840f));

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(RegisterForm.Ground);
            if (Width < 10 || Height < 10) return;
            float k = Fit(Width, Height), ox = (Width - 1920 * k) / 2f, oy = (Height - 1080 * k) / 2f;
            // the mark (the film's logo box: 280x245 at 820,160), the word (136 px, top 450) and the line (40 px) with the rule
            float markH = 245 * k * 0.96f, markW = (float)(markH * Brand.MarkWidth / Brand.MarkHeight);
            Brand.DrawAlone(g, false, ox + 960 * k - markW / 2f, oy + (160 + 245 / 2f) * k - markH / 2f, markH);
            float top = oy + 444 * k;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var word = new Font("Segoe UI Semibold", Math.Max(6f, 136 * k), GraphicsUnit.Pixel))
            using (var sub = new Font("Segoe UI", Math.Max(5f, 40 * k), GraphicsUnit.Pixel))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
            using (var mainBrush = new SolidBrush(Main))
            using (var subBrush = new SolidBrush(Second))
            using (var rule = new SolidBrush(Accent))
            {
                g.DrawString("DeepCarve", word, mainBrush, new RectangleF(ox, top, 1920 * k, 160 * k), center);
                float subTop = top + (136 + 34) * k;   // Segoe UI sits lower in its line than Geist
                g.DrawString(RegisterForm.WelcomeWords, sub, subBrush, new RectangleF(ox, subTop, 1920 * k, 60 * k), center);
                float ruleTop = subTop + (52 + 20) * k;
                using (var p = Brand.Rounded(new RectangleF(ox + 960 * k - 90 * k, ruleTop, 180 * k, Math.Max(2f, 6 * k)), 3 * k)) g.FillPath(rule, p);
            }
        }
    }

    /// <summary>The pages the registration form shows (RegisterForm serves them from memory; never written to disk).</summary>
    internal static class RegisterPage
    {
        /// <summary>The page for an address of setup's own host: the animation, the real form page, and the stand-in only
        /// in picture mode (the screenshots). Anything else is null (not found).</summary>
        internal static string For(string uri, bool picture)
        {
            if (uri == RegisterForm.PageUrl) return Real();
            if (uri == RegisterForm.IntroUrl) return Intro();
            if (picture && uri == RegisterForm.StandInUrl) return StandIn();
            return null;
        }

        private static string _intro;
        private static bool _introMade;

        /// <summary>
        /// The owner's intro animation (Intro\intro.html, built into setup as DeepCarve.intro.html) with its two pictures
        /// put in as data addresses, so the page needs nothing from the network or the disk: the owner's logo.svg, and Geist
        /// (ui\fonts\Geist-Variable.woff2, SIL Open Font License; its license text is built in beside it as
        /// DeepCarve.intro-geist-OFL.txt). Without the font inside, the page uses Segoe UI Variable Display. Null when the
        /// page itself is not inside this setup (then the still welcome shows).
        /// </summary>
        internal static string Intro()
        {
            if (_introMade) return _intro;
            _introMade = true;
            var page = Resource("DeepCarve.intro.html");
            if (page == null) return null;
            var html = Encoding.UTF8.GetString(page);
            var logo = Resource("DeepCarve.intro-logo.svg");
            var font = Resource("DeepCarve.intro-geist.woff2");
            html = html.Replace("%LOGO_SVG%", logo == null ? "data:image/svg+xml;base64," : "data:image/svg+xml;base64," + Convert.ToBase64String(logo));
            html = font != null && GeistLicence() != null
                ? html.Replace("%GEIST_WOFF2%", "data:font/woff2;base64," + Convert.ToBase64String(font))
                : Regex.Replace(html, @"@font-face[^\n]*%GEIST_WOFF2%[^\n]*\n", "");
            return _intro = html;
        }

        /// <summary>Geist's license text built into setup with the font (null when it is not inside).</summary>
        internal static string GeistLicence()
        {
            var b = Resource("DeepCarve.intro-geist-OFL.txt");
            return b == null ? null : Encoding.UTF8.GetString(b);
        }

        /// <summary>Whether the animation's page carries Geist (for the screenshots' note).</summary>
        internal static bool HasGeist => Intro() != null && !Intro().Contains("%GEIST_WOFF2%") && Intro().Contains("data:font/woff2;base64,");

        private static byte[] Resource(string name)
        {
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
                }
            }
            catch { return null; }
        }

        /// <summary>
        /// What the page tells setup, and nothing more: the name of a HubSpot form event with the form id, a legacy
        /// hsFormCallback message's name with its form id and sender, or that the form script did not load. Not the fields
        /// (a legacy "sent" message carries what was typed: it is not passed on), except the five the Trial edition's phone
        /// check starts from (<see cref="FieldsBridge"/>). Listeners are in place before the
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
</script>" + FieldsBridge;

#if DEEPCARVE_TRIAL
        /// <summary>
        /// The Trial edition's phone check starts from what was typed into the form: once HubSpot says it was sent, the page
        /// passes the five fields (first name, last name, company, phone, email; nothing else) as "fields|{json}", read with
        /// HubSpot's own form API (HubSpotFormsV4.getFormFromEvent(e).getFormFieldValues()). Setup keeps them in memory, shows
        /// them on the phone check and sends them only to deepcarve.design. When HubSpot gives none, they are typed there.
        /// </summary>
        private const string FieldsBridge = @"
<script>
(function () {
  var NAMES = ['firstname', 'lastname', 'company', 'phone', 'email'];
  function send(list) {
    try {
      var o = {}, any = false;
      (list || []).forEach(function (f) {
        var n = String((f && f.name) || '').split('/').pop().toLowerCase(), v = f && f.value;
        if (NAMES.indexOf(n) >= 0 && (typeof v === 'string' || typeof v === 'number')) { o[n] = String(v).slice(0, 200); any = true; }
      });
      if (any) window.chrome.webview.postMessage('fields|' + JSON.stringify(o));
    } catch (e) { }
  }
  window.addEventListener('hs-form-event:on-submission:success', function (e) {
    try {
      var form = window.HubSpotFormsV4 && window.HubSpotFormsV4.getFormFromEvent(e);
      if (form && form.getFormFieldValues) Promise.resolve(form.getFormFieldValues()).then(send, function () { });
    } catch (x) { }
  }, true);
  window.deepcarveFields = send;
})();
</script>";
#else
        private const string FieldsBridge = "";
#endif

        private const string Style = @"<style>
  :root { color-scheme: light; }
  html, body { margin: 0; background: #ffffff; color: #111827; font-family: 'Segoe UI', system-ui, sans-serif; font-size: 15px; }
  main { max-width: 640px; margin: 0 auto; padding: 6px 28px 20px; }
</style>";

        /// <summary>The real page: the owner's HubSpot snippet, unchanged, and nothing above or under it (owner, 2026-12-11:
        /// no heads up about the form, so all the room is HubSpot's form and its Submit).</summary>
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
    if (window.deepcarveFields) window.deepcarveFields(Array.prototype.map.call(document.querySelectorAll('#f input'), function (i) { return { name: '0-1/' + i.name, value: i.value }; }));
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
