using System;
using System.Collections.Generic;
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
    /// by tools\make-setup.ps1 -Register). The order (RegisterSteps in SetupFlow.cs):
    ///   1. the owner's exported hello film (Intro\hello.mp4, H.264 + AAC, ~12.4 s, music baked in), played full-window
    ///      WITH SOUND without the header and the step bar; then it holds on the film's clean solid tail (#F0F7FF) and
    ///      Get started can be pressed (or Enter). The video and the page are served from memory at
    ///      https://setup.deepcarve.example (a name that never resolves; nothing is loaded from the network). If the video
    ///      cannot play or prefers-reduced-motion is set, the hand-built recreation (Intro\intro.html) is shown held on its
    ///      end frame (the logo with the wordmark); without WebView2, a still welcome (the logo and
    ///      "Welcome. Let's get you set up.") is drawn instead. Get started waits for the film's end (its postMessage
    ///      "intro|end"), or the fallback, or Skip: never a fixed timer;
    ///   (only when CorelDRAW 2026 was not found in its usual place: "Where is CorelDRAW?", the folder box and Browse;)
    ///   2. setup's own registration form (owner, 2026-12-12: no embedded third-party form; RegisterTrial.cs): first name, last
    ///      name, company (optional), email and mobile phone, checked here with the website's own rules, then sent only to
    ///      download.deepcarve.design (POST /api/trial/start; the site keeps the lead). Then the phone check (a code by text
    ///      message) and this computer's trial key. No key: the help screen with DeepCarve's phone and email. Not available
    ///      (the owner's block list): its own screen, Close only;
    ///   3. once the key is had, the download starts by itself: the website's link, checked by size and SHA-256 (SetupFlow
    ///      with Register in place of the sign-in; InstallSteps.cs), always with the DeepCarve workspace and the DeepCarve
    ///      Files shortcuts;
    ///   4. what was installed, and "restart CorelDRAW".
    /// Nothing is downloaded or installed before the key is had. Nothing is stored on this PC about the registration except
    /// the trial key and its signed answer after the install (Documents\DeepCarve\License). The browser's data folder is a
    /// new temp folder each run, deleted when setup closes.
    /// </summary>
    internal sealed partial class RegisterForm : Form
    {
        internal const string Host = "setup.deepcarve.example";
        /// <summary>The intro: the exported hello film (intro-video.html plays Intro\hello.mp4), served from memory (never
        /// from a file or the network).</summary>
        internal const string IntroUrl = "https://" + Host + "/intro.html";
        /// <summary>The hand-built recreation (Intro\intro.html), the intro's fallback: served from memory, held on its end
        /// frame (recreation.html#end) when the video cannot play or prefers-reduced-motion is set.</summary>
        internal const string RecreationUrl = "https://" + Host + "/recreation.html";
        /// <summary>The exported film itself (Intro\hello.mp4), served from memory as a byte[] resource (no temp file, no
        /// network); intro-video.html names it by this address.</summary>
        internal const string Mp4Url = "https://" + Host + "/hello.mp4";
        internal const string WelcomeWords = "Welcome. Let’s get you set up.";
        /// <summary>The registration is the Trial edition's (the registration setup is always built as Trial).</summary>
        internal const string NotTrialWords = "This registration setup was not built as the DeepCarve trial, so it can't register. Ask DeepCarve for a new setup.";
        /// <summary>A last-ditch safety only: Get started can be pressed this long after the film opened even if its page
        /// never said it ended and never fell back (the film is ~12.4 s; the end message, the fallback and Skip are the real
        /// gate, so this is well above the film's length and never gates it early).</summary>
        internal static TimeSpan IntroLimit = TimeSpan.FromSeconds(20);
        /// <summary>The film's ground colour, around the animation and behind the still welcome.</summary>
        internal static readonly Color Ground = Color.FromArgb(0xF0, 0xF7, 0xFF);

        private readonly bool _picture;                 // made by Screenshots.cs: no flow, no download, no install
        /// <summary>Set by the screenshots (Screenshots.cs) so a real (non-picture) window reserves its key with no network
        /// call: /api/trial/open is stubbed to a reserved key. Screenshot mode makes NO network calls.</summary>
        internal static bool StubOpenReserved;
        private readonly BrandHeader _header = new BrandHeader("Registration setup");
        private readonly StepBar _stepBar = new StepBar(RegisterSteps.Bar);
        private readonly Panel _content = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        private readonly Panel _footer = new Panel { Dock = DockStyle.Bottom, Height = 68, BackColor = Color.White };
        private readonly Label _footNote = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Brand.Muted };
        private readonly BrandButton _primary = new BrandButton("Get started", true);
        private readonly BrandButton _secondary = new BrandButton("Cancel", false);

        // the animation (the window's only browser) and, without WebView2, the still welcome
        private readonly IntroStill _still = new IntroStill { Dock = DockStyle.Fill };
        private readonly System.Windows.Forms.Timer _introTimer = new System.Windows.Forms.Timer();
        private bool _introEnded;

        // "Where is CorelDRAW?" (only when it was not found)
        private readonly TableLayoutPanel _folderPage;
        private readonly TextBox _folder = new TextBox();
        private readonly BrandButton _browse = new BrandButton("Browse…", false);
        private readonly Label _folderNote = new Label { AutoSize = true, ForeColor = Brand.Muted, Margin = new Padding(0, 4, 0, 16) };

        // the animation's page
        private readonly Panel _introPage = new Panel { Dock = DockStyle.Fill, BackColor = Ground };
        private readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
        private string _dataFolder;
        private StartOnce<CoreWebView2> _browser;
        private CoreWebView2Environment _env;
        private readonly List<string> _dataFolders = new List<string>();

        // download, install, done, problem
        private readonly TableLayoutPanel _progressPage, _donePage, _problemPage;
        private readonly Label _progressTitle = Title(""), _progressLine = Para(""), _doneTitle = Title(""), _doneList = Para(""), _doneNext = Para("");
        private readonly Label _problemTitle = Title("Setup stopped"), _problemText = Para("");
        private readonly ProgressBar _bar = new ProgressBar { Dock = DockStyle.Fill, Height = 12, Minimum = 0, Maximum = 100, Margin = new Padding(0, 6, 0, 18) };
        private readonly TextBox _log = new TextBox { Multiline = true, ReadOnly = true, TabStop = false, ScrollBars = ScrollBars.Vertical, BackColor = Brand.Soft, BorderStyle = BorderStyle.FixedSingle, Dock = DockStyle.Fill };

        private bool _busy, _installing;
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
            // display scale, as the small setup does (Program.cs). 760 tall when there is room, so the form and the phone
            // check fit without scrolling on a 1080p screen at 100%.
            ClientSize = new Size(760, Brand.FitHeight(760, 520, Screen.PrimaryScreen.WorkingArea.Height, Brand.Scale(this), 80));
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

            // 1. the animation: in the window's one browser; the still welcome without WebView2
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

            _web.Visible = false;
            _introPage.Controls.Add(_web);

            // 3. download and install
            _progressPage = Page(_progressTitle, _progressLine, _bar, Heading("Details"), _log);
            // 4. done
            _donePage = Page(_doneTitle, _doneList, _doneNext);
            // 5. a problem
            _problemPage = Page(_problemTitle, _problemText);
            _problemText.ForeColor = Brand.Ink;

            // every page is in the window from the start (hidden), so Windows Forms scales them all with the display
            var pages = new List<Control> { _still, _folderPage, _introPage, _progressPage, _donePage, _problemPage };
#if DEEPCARVE_TRIAL
            pages.AddRange(MakeTrialPages());   // the form, the phone check, the help screen and "not available" (RegisterTrial.cs)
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
            ShowPage(_introPage, RegisterSteps.BarStep(RegisterScreen.Intro));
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
                page.RowStyles.Add(rows[i] is TextBox tb && tb.Multiline ? new RowStyle(SizeType.Percent, 100f) : new RowStyle(SizeType.AutoSize));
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
            _web.DefaultBackgroundColor = Ground;
            ShowPage(_introPage, RegisterSteps.BarStep(RegisterScreen.Intro));
            _footNote.Text = "Setup version " + Brand.Version + ".";
            Buttons("Get started", GetStarted, "Cancel", Close, primaryEnabled: false);
            _introTimer.Stop();
            _introTimer.Interval = (int)IntroLimit.TotalMilliseconds;
            _introTimer.Start();
            OpenIntro();
#if DEEPCARVE_TRIAL
            // reserve this PC's trial key while the welcome film plays (owner, 2026-12-12): Get started waits for it
            BeginOpen();
#endif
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
            // Get started still waits for the reserved key (ReadyIfOpen), so the still welcome does not jump the gate
            Buttons("Get started", GetStarted, "Cancel", Close, primaryEnabled: false);
            ReadyIfOpen();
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
            ReadyIfOpen();
        }

        /// <summary>Lets Get started be pressed once the intro has ended AND (Trial) /api/trial/open has reserved a key
        /// (RegisterTrial.cs settles the open). A block or a failure shows its own screen instead of this gate.</summary>
        private void ReadyIfOpen()
        {
            if (IsDisposed || Showing != RegisterScreen.Intro || !_introEnded) return;
#if DEEPCARVE_TRIAL
            if (_openPending) return;   // still reserving the key; the form opens only after a 200 from /open
#endif
            _primary.Enabled = true;
            if (!_web.ContainsFocus) ActiveControl = _primary;
        }

        /// <summary>Get started: the form, or first "Where is CorelDRAW?" when CorelDRAW was not found.</summary>
        private void GetStarted()
        {
            if (_busy || _picture || Showing != RegisterScreen.Intro || !_introEnded) return;
#if DEEPCARVE_TRIAL
            if (_openPending) return;   // no form without a reserved key (owner, 2026-12-12)
#endif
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
                    // the key had once in this run: Try again after a failed download does not ask for it again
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
                    // not available (the owner's block list): its own screen, Close only, nothing downloaded (RegisterTrial.cs)
                    if (r.NotAvailable) { ShowNotAvailable(r.Message); return; }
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

        // ---- the registration

        /// <summary>The registration: setup's own form, then the phone check that gets this computer its trial key
        /// (RegisterTrial.cs). Window thread.</summary>
        private Task<Registration> RegisterAsync()
        {
#if DEEPCARVE_TRIAL
            return AskRegistrationAsync();
#else
            return Task.FromResult(new Registration { Done = false, Message = NotTrialWords });
#endif
        }

        // ---- the animation's browser

        /// <summary>The browser of the animation, for the screenshots (null until it is up).</summary>
        internal CoreWebView2 Browser => _web.CoreWebView2;
        internal WebView2 BrowserControl => _web;
        /// <summary>The browser's temp data folder (for the screenshots' check that no page file is in it).</summary>
        internal string DataFolder => _dataFolder;

        /// <summary>The browser of the animation, made once (its data folder a new temp folder). A start that failed is
        /// not kept: the next showing of the animation starts it again (review, 2026-12-11). Window thread.</summary>
        private Task<CoreWebView2> BrowserAsync() => (_browser ?? (_browser = new StartOnce<CoreWebView2>(MakeBrowserAsync))).Get();

        private async Task<CoreWebView2> MakeBrowserAsync()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(RegisterForm));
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
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light;
            // the handlers are methods, taken off before they are put on, so a start made again never doubles them
            core.WebResourceRequested -= OnPageRequested;
            core.NavigationStarting -= OnNavigationStarting;
            core.NavigationCompleted -= OnNavigationCompleted;
            core.NewWindowRequested -= OnNewWindowRequested;
            core.WebMessageReceived -= OnWebMessage;
            core.ProcessFailed -= OnProcessFailed;
            // the page comes from memory (RegisterPage.For), never from a file or the network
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

        /// <summary>One of the two pages served from memory for this window (the film page or its recreation fallback),
        /// ignoring any #fragment the browser adds (recreation.html#end).</summary>
        private static bool IsIntroUrl(string uri)
        {
            if (string.IsNullOrEmpty(uri)) return false;
            int cut = uri.IndexOfAny(new[] { '#', '?' });
            if (cut >= 0) uri = uri.Substring(0, cut);
            return uri == IntroUrl || uri == RecreationUrl;
        }

        private void OnPageRequested(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            var env = _env ?? ((CoreWebView2)sender).Environment;
            // the exported film itself: the mp4 bytes from memory (no temp file, no network), with byte-range support
            // so WebView2's media pipeline can start playing it
            if (e.Request.Uri == Mp4Url)
            {
                var mp4 = RegisterPage.Mp4();
                e.Response = mp4 == null ? env.CreateWebResourceResponse(null, 404, "Not Found", "") : Mp4Response(env, e.Request, mp4);
                return;
            }
            var html = RegisterPage.For(e.Request.Uri);
            e.Response = html == null
                ? env.CreateWebResourceResponse(null, 404, "Not Found", "")
                : env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)), 200, "OK",
                                                "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        }

        /// <summary>The film's bytes as a resource response, serving a byte range (206) when the media pipeline asks for
        /// one, else the whole file (200). The mp4 is ~10 MB, well within int range for a MemoryStream window.</summary>
        private static CoreWebView2WebResourceResponse Mp4Response(CoreWebView2Environment env, CoreWebView2WebResourceRequest req, byte[] mp4)
        {
            long total = mp4.LongLength, start = 0, end = total - 1;
            bool partial = false;
            string range = null;
            try { if (req.Headers.Contains("Range")) range = req.Headers.GetHeader("Range"); } catch { /* no Range header */ }
            if (range != null)
            {
                var m = Regex.Match(range, @"bytes=(\d*)-(\d*)");
                if (m.Success)
                {
                    string s = m.Groups[1].Value, en = m.Groups[2].Value;
                    if (s.Length > 0) { long.TryParse(s, out start); partial = true; }
                    else if (en.Length > 0) { long n; long.TryParse(en, out n); start = Math.Max(0, total - n); partial = true; }   // bytes=-N (suffix)
                    if (s.Length > 0 && en.Length > 0) long.TryParse(en, out end);
                    if (start < 0) start = 0;
                    if (end >= total) end = total - 1;
                    if (start > end) { start = 0; end = total - 1; partial = false; }
                }
            }
            long len = end - start + 1;
            var body = new MemoryStream(mp4, (int)start, (int)len, false, false);
            var headers = "Content-Type: video/mp4\r\nAccept-Ranges: bytes\r\nCache-Control: no-store\r\nContent-Length: " + len +
                          (partial ? "\r\nContent-Range: bytes " + start + "-" + end + "/" + total : "");
            return env.CreateWebResourceResponse(body, partial ? 206 : 200, partial ? "Partial Content" : "OK", headers);
        }

        // only the two pages served from memory open in this window; nothing else opens, here or in another window
        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (IsIntroUrl(e.Uri)) return;
            e.Cancel = true;
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            // neither the film page nor its recreation could open: the still welcome drawn by Windows Forms
            if (!e.IsSuccess && Showing == RegisterScreen.Intro && !_introEnded && IsIntroUrl(((CoreWebView2)sender).Source)) ShowIntroStill();
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e) => e.Handled = true;

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string line;
            try { line = e.TryGetWebMessageAsString(); } catch { return; }
            // the film page (or its recreation fallback) says only that it ended, and Enter
            if (IsIntroUrl(e.Source)) OnIntro(line);
        }

        private void OnProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            if (Showing == RegisterScreen.Intro) ShowIntroStill();
        }

        private void OnIntro(string line)
        {
            if (Showing != RegisterScreen.Intro) return;
            if (line == "intro|end") IntroEnded();
            else if (line == "intro|start" && _introEnded) _primaryAction?.Invoke();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // never closed half way through the install (Windows' own shutdown still closes it)
            if (_installing && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // the animation starts once the window is on screen (not while it is still being made)
            if (Showing == RegisterScreen.Intro && !_still.Visible && !_introEnded) ShowIntro();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _introTimer.Stop();
            try { _web.Dispose(); } catch { /* best effort */ }
            // the browser's data folders (one per start of the browser): taken out once the browser has let go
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

    /// <summary>The pages the registration setup's browser shows, and the film itself, all served from memory (never
    /// written to disk): the film page (intro-video.html, which plays Intro\hello.mp4), the hand-built recreation
    /// (intro.html, the fallback) and the mp4 bytes.</summary>
    internal static class RegisterPage
    {
        /// <summary>The page for an address of setup's own host: the film page, or its recreation fallback. The mp4 itself
        /// is bytes (see <see cref="Mp4"/>), served by RegisterForm.OnPageRequested, not here. Anything else is null.</summary>
        internal static string For(string uri)
        {
            if (uri == RegisterForm.IntroUrl) return Intro();
            if (uri == RegisterForm.RecreationUrl) return Recreation();
            return null;
        }

        private static string _intro;
        private static bool _introMade;

        /// <summary>
        /// The film page (Intro\intro-video.html, built into setup as DeepCarve.intro-video.html): it plays the owner's
        /// exported film with sound, served from memory. The page carries no logo or font of its own (its fallback, the
        /// recreation, holds them), so it is served verbatim. Null when the page itself is not inside this setup (then the
        /// still welcome shows).
        /// </summary>
        internal static string Intro()
        {
            if (_introMade) return _intro;
            _introMade = true;
            var page = Resource("DeepCarve.intro-video.html");
            return _intro = page == null ? null : Encoding.UTF8.GetString(page);
        }

        private static byte[] _mp4;
        private static bool _mp4Made;

        /// <summary>The exported film's bytes (Intro\hello.mp4, built in as DeepCarve.intro.mp4), held in memory while setup
        /// runs and served on setup's virtual host; null when it is not inside this setup (then the video errors and the
        /// recreation fallback shows). ~10 MB (owner accepted the size).</summary>
        internal static byte[] Mp4()
        {
            if (_mp4Made) return _mp4;
            _mp4Made = true;
            return _mp4 = Resource("DeepCarve.intro.mp4");
        }

        /// <summary>Whether the exported film is inside this setup (for the screenshots' note).</summary>
        internal static bool HasVideo => Mp4() != null && Mp4().Length > 0;

        private static string _recreation;
        private static bool _recreationMade;

        /// <summary>
        /// The hand-built recreation (Intro\intro.html, built in as DeepCarve.intro.html), the intro's fallback when the
        /// video cannot play or prefers-reduced-motion is set, with its two pictures put in as data addresses so the page
        /// needs nothing from the network or the disk: the owner's logo.svg, and Geist (ui\fonts\Geist-Variable.woff2, SIL
        /// Open Font License; its license text is built in beside it as DeepCarve.intro-geist-OFL.txt). Without the font
        /// inside, the page uses Segoe UI Variable Display. Null when the page itself is not inside this setup.
        /// </summary>
        internal static string Recreation()
        {
            if (_recreationMade) return _recreation;
            _recreationMade = true;
            var page = Resource("DeepCarve.intro.html");
            if (page == null) return null;
            var html = Encoding.UTF8.GetString(page);
            var logo = Resource("DeepCarve.intro-logo.svg");
            var font = Resource("DeepCarve.intro-geist.woff2");
            html = html.Replace("%LOGO_SVG%", logo == null ? "data:image/svg+xml;base64," : "data:image/svg+xml;base64," + Convert.ToBase64String(logo));
            html = font != null && GeistLicence() != null
                ? html.Replace("%GEIST_WOFF2%", "data:font/woff2;base64," + Convert.ToBase64String(font))
                : Regex.Replace(html, @"@font-face[^\n]*%GEIST_WOFF2%[^\n]*\n", "");
            return _recreation = html;
        }

        /// <summary>Geist's license text built into setup with the font (null when it is not inside).</summary>
        internal static string GeistLicence()
        {
            var b = Resource("DeepCarve.intro-geist-OFL.txt");
            return b == null ? null : Encoding.UTF8.GetString(b);
        }

        /// <summary>Whether the recreation fallback carries Geist (for the screenshots' note).</summary>
        internal static bool HasGeist => Recreation() != null && !Recreation().Contains("%GEIST_WOFF2%") && Recreation().Contains("data:font/woff2;base64,");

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

    }
}
