#if DEEPCARVE_TRIAL
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeepCarve.Licensing;
using DeepCarve.Shared;

namespace DeepCarve.Setup
{
    /// <summary>The steps of the registration: the form (Details), the code (Code), a different number (NewNumber).</summary>
    internal enum PhoneStage { Details, Code, NewNumber }

    /// <summary>
    /// The registration setup's form and trial start (Trial edition only).
    ///   The form (owner, 2026-12-12: our own branded form in place of the embedded third-party one): setup's own Windows
    ///   form, no web page: First name, Last name, Company (optional), Email, Mobile phone. Tab goes through the boxes in
    ///   that order, Enter sends. Each box is checked with the website's own rules before anything is sent (TrialContact:
    ///   names required up to 100, company up to 200, an email up to 254 by the site's pattern, a phone number by
    ///   lib\keys.js normalizePhone; the boxes take no more than the site keeps) and a box that is not right says so under
    ///   it. Send code posts the five fields, this PC's id and setup's version to download.deepcarve.design
    ///   /api/trial/start, which keeps the lead itself and texts the code (setup holds no Twilio or CRM credentials).
    ///   The owner's block list (TrialBlock) is checked here too: a match is still sent (the lead is kept), then "not
    ///   available" whatever the answer. The site's 403 not_available is the same screen.
    ///   The phone check: the code (4 to 10 digits, as the website takes), Send a new code (same number), Use a different
    ///   number. A wrong code says the tries left (3 per code). This PC already had its trial (trial_used): the help screen.
    ///   No key (no internet, the website closed or refused, one computer per key): nothing is downloaded, the help screen
    ///   "Contact DeepCarve: 330 222 8060, support@deepcarve.online" with Try again and Close.
    ///   Not available: "The DeepCarve trial install is not available. ..." with Close only: no Try again, no download.
    ///   After the install: the key and its signed answer are written to Documents\DeepCarve\License (TrialStore), where
    ///   the add-on reads them, so CorelDRAW never asks for a key.
    /// What was typed is kept in memory only and sent only to download.deepcarve.design (or, for the tests, a server on
    /// this PC given with --trial-site).
    /// </summary>
    internal sealed partial class RegisterForm
    {
        private TableLayoutPanel _regPage, _phonePage, _helpPage, _notAvailablePage;
        // the form's boxes, with the site's limits as their MaxLength
        private readonly TextBox _first = Box(TrialContact.NameMax), _last = Box(TrialContact.NameMax), _company = Box(TrialContact.CompanyMax),
                                 _email = Box(TrialContact.EmailMax), _phone = Box(TrialContact.PhoneMax);
        private readonly Dictionary<string, Label> _fieldErrors = new Dictionary<string, Label>();
        private readonly Label _formMessage = Para("");
        // the phone check
        private readonly TextBox _number = Box(TrialContact.PhoneMax);
        private readonly Label _numberHeading = Heading("Mobile phone number");
        private readonly TextBox _code = new TextBox { MaxLength = TrialSignup.CodeMaxDigits, Width = 150, Font = Brand.Strong(14f), TextAlign = HorizontalAlignment.Center, Margin = new Padding(0, 2, 0, 8) };
        private readonly Label _codeHeading = Heading("Code from the text message");
        private readonly FlowLayoutPanel _codeRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
        private readonly LinkLabel _again = new LinkLabel { Text = TrialSignup.NewCodeLink, AutoSize = true, Margin = new Padding(18, 12, 0, 0) };
        private readonly LinkLabel _other = new LinkLabel { Text = "Use a different number", AutoSize = true, Margin = new Padding(18, 12, 0, 0) };
        private readonly Label _phoneIntro = Para(""), _phoneMessage = Para("");
        private readonly Label _helpText = Para(TrialSignup.HelpWords);
        private readonly Label _notAvailableText = Para(TrialSignup.NotAvailableWords);
        private TaskCompletionSource<Registration> _phoneDone;
        private TrialSignup _signup;
        /// <summary>True from the welcome launch until /api/trial/open has settled (RegisterForm.ReadyIfOpen gates Get
        /// started on it): the form cannot open before a key is reserved (owner, 2026-12-12).</summary>
        private bool _openPending;
        private PhoneStage _stage;
        private bool _phoneBusy;
        /// <summary>429 too_many_codes with a retryAfter up to an hour (TrialSignup.WaitUntilUtc): the screen stays, says
        /// the minutes left (counted down once a second) and holds back the sends the wait is for.</summary>
        private readonly System.Windows.Forms.Timer _waitTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        private DateTime? _waitUntil;
        private string _waitLimit;
        private bool _waitWordsShown;

        private static TextBox Box(int max) => new TextBox { Dock = DockStyle.Fill, MaxLength = max, Margin = new Padding(0, 2, 12, 0) };

        /// <summary>The trial start's address: download.deepcarve.design, or a server on this PC given with --trial-site (tests).</summary>
        internal static string TrialBase => TrialSite.Pick(TrialSite.FromArgs(Environment.GetCommandLineArgs()));

        private IEnumerable<Control> MakeTrialPages()
        {
            // ---- the form: two columns (first and last name), then one box a row
            var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            int tab = 0;
            void Field(string key, string label, bool required, TextBox box, int col, int row, int span = 1)
            {
                var l = new Label { Text = label, AutoSize = true, ForeColor = Brand.Ink, Margin = new Padding(0, 6, 0, 0) };
                if (required) l.Text += " *";
                var err = new Label { AutoSize = true, ForeColor = Brand.Bad, Font = Brand.Text(8.75f), Margin = new Padding(0, 2, 12, 4), Visible = false };
                grid.Controls.Add(l, col, row * 3);
                grid.Controls.Add(box, col, row * 3 + 1);
                grid.Controls.Add(err, col, row * 3 + 2);
                if (span > 1) { grid.SetColumnSpan(l, span); grid.SetColumnSpan(box, span); grid.SetColumnSpan(err, span); }
                box.TabIndex = tab++;
                box.AccessibleName = label;
                _fieldErrors[key] = err;
                // a box that is typed in again loses its words (they come back on Send code if it is still not right)
                box.TextChanged += (s, e) => { if (err.Visible) { err.Visible = false; err.Text = ""; } };
            }
            Field("first", "First name", true, _first, 0, 0);
            Field("last", "Last name", true, _last, 1, 0);
            Field("company", "Company (optional)", false, _company, 0, 1, 2);
            Field("email", "Email", true, _email, 0, 2, 2);
            Field("phone", "Mobile phone (it gets the text message)", true, _phone, 0, 3, 2);
            _email.KeyPress += (s, e) => { if (e.KeyChar == ' ') e.Handled = true; };
            var intro = Para("Fill in your details to start your 30-day DeepCarve trial. DeepCarve texts a code to your mobile " +
                             "phone to check it, then the download starts. Fields marked * are needed.");
            var note = new Label { Text = "US numbers: 10 digits, with the area code. Other countries: + and the country code.", AutoSize = true, ForeColor = Brand.Muted, Font = Brand.Text(8.75f), Margin = new Padding(0, 0, 0, 8) };
            _regPage = Page(Title("Register your copy of DeepCarve"), intro, grid, note, _formMessage);

            // ---- the phone check
            _codeRow.Controls.Add(_code);
            _codeRow.Controls.Add(_again);
            _codeRow.Controls.Add(_other);
            _code.KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
            _number.Dock = DockStyle.None;
            _number.Width = 320;
            _number.Margin = new Padding(0, 2, 0, 10);
            _waitTimer.Tick += (s, e) => ApplyWait();
            FormClosed += (s, e) => _waitTimer.Stop();
            _again.LinkClicked += (s, e) => { if (!_picture) _ = SendAgainAsync(); };
            _other.LinkClicked += (s, e) => { if (!_picture) ShowPhoneCheck(PhoneStage.NewNumber, "Type the number that can get text messages, then press Send code."); };
            _phonePage = Page(Title("Check your phone"), _phoneIntro, _numberHeading, _number, _codeHeading, _codeRow, _phoneMessage);

            // ---- the help screen, and "not available"
            var phone = new Label { Text = LicenseWords.Phone, Font = Brand.Strong(17f), ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
            var email = new Label { Text = LicenseWords.Email, Font = Brand.Strong(17f), ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
            _helpPage = Page(Title("Contact DeepCarve"), _helpText, Heading("Phone"), phone, Heading("Email"), email);
            _notAvailableText.Font = Brand.Text(11f);
            _notAvailablePage = Page(Title("Not available"), _notAvailableText);
            return new Control[] { _regPage, _phonePage, _helpPage, _notAvailablePage };
        }

        private TrialContact Typed() => new TrialContact { FirstName = _first.Text, LastName = _last.Text, Company = _company.Text, Email = _email.Text, Phone = _phone.Text };

        /// <summary>The form and the phone check until the key is had (Done, with the download link the website gave), the
        /// help screen is needed (NeedsHelp) or the trial is not available (NotAvailable): nothing downloads then. The key
        /// had once in this run is kept for Try again.</summary>
        private Task<Registration> AskRegistrationAsync()
        {
            if (_signup != null && _signup.Done) return Task.FromResult(KeyRegistration());
            // the signup was made at /api/trial/open (BeginOpen), the key already reserved; reuse it so /start,/phone,/verify
            // run on the same PC id. A fresh one only when open was skipped (the key-help Try again clears it).
            if (_signup == null) _signup = NewSignup();
            _phoneDone = new TaskCompletionSource<Registration>(TaskCreationOptions.RunContinuationsAsynchronously);
            ShowRegistrationForm(null);
            return _phoneDone.Task;
        }

        private TrialSignup NewSignup() => new TrialSignup(new TrialStartClient(WebSetup.Http, TrialBase), MachineId.Current(), Brand.Version);

        // ---- /api/trial/open: reserve the key as the launcher opens (owner, 2026-12-12) -------------------------------

        /// <summary>Starts /api/trial/open while the welcome film plays, before the form. A reserved key lets Get started
        /// through (ReadyIfOpen); a block or closed shows the "not available" screen; anything else the help/contact screen
        /// with Try again (which re-runs /open). The form never opens without a reserved key.</summary>
        private void BeginOpen()
        {
            if (_picture) return;                 // the screenshots make no network calls
            _signup = NewSignup();
            _openPending = true;
            if (StubOpenReserved) { _openPending = false; ReadyIfOpen(); return; }   // screenshots' real-window test: no network
            var sg = _signup;
            Task.Run(() => sg.OpenAsync(CancellationToken.None)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() => OpenSettled(sg, t)));
            }, TaskScheduler.Default);
        }

        private void OpenSettled(TrialSignup sg, Task t)
        {
            if (IsDisposed || sg != _signup) return;   // a newer Try again replaced it
            _openPending = false;
            if (sg.NotAvailable) { ShowNotAvailable(TrialSignup.NotAvailableWords); return; }
            if (sg.Opened && !t.IsFaulted) { ReadyIfOpen(); return; }
            ShowHelp(TrialSignup.OpenHelpWords, fromOpen: true);   // bad_request, slow_down that stayed, no answer, a fault
        }

        /// <summary>Try again on the open help screen: reserve the key again (the owner's rule records the PC at open),
        /// replaying the welcome from the top.</summary>
        internal void RetryOpen()
        {
            _signup = null;
            _openPending = false;
            _waitUntil = null;
            ShowIntro();
        }

        /// <summary>The key is had: the website's link, the only download (checked by size and SHA-256, its host and every
        /// redirect on TrialSite.DownloadHosts, the trial gate required; no link: the help screen; TrialSignup.ToRegistration).</summary>
        private Registration KeyRegistration() => _signup.ToRegistration(LinkReleaseSource.MakeHttp());

        /// <summary>The form, with plain words under it (null: none). What was typed stays in the boxes.</summary>
        internal void ShowRegistrationForm(string message)
        {
            Showing = RegisterScreen.Form;
            _stage = PhoneStage.Details;
            ShowPage(_regPage, RegisterSteps.BarStep(RegisterScreen.Form));
            SetFormMessage(message);
            _waitWordsShown = false;
            _footNote.Text = "What you type here goes only to DeepCarve (" + TrialSite.Host + "). Message and data rates may apply.";
            Buttons("Send code", () => _ = SendAsync(), "Cancel", Close);
            AcceptButton = _primary;   // Enter sends the form
            var firstBad = FirstBadBox();
            (firstBad ?? (_first.Text.Length == 0 ? _first : _phone)).Focus();
            ApplyWait();
        }

        private void SetFormMessage(string message)
        {
            _formMessage.Text = message ?? "";
            _formMessage.ForeColor = Brand.Bad;
            _formMessage.Visible = !string.IsNullOrEmpty(message);
        }

        private TextBox BoxFor(string key) => key == "first" ? _first : key == "last" ? _last : key == "company" ? _company : key == "email" ? _email : _phone;

        private TextBox FirstBadBox()
        {
            foreach (var k in new[] { "first", "last", "company", "email", "phone" })
                if (_fieldErrors.TryGetValue(k, out var l) && l.Visible) return BoxFor(k);
            return null;
        }

        /// <summary>Words under one box (null: none).</summary>
        private void FieldError(string key, string words)
        {
            if (!_fieldErrors.TryGetValue(key, out var l)) return;
            l.Text = words ?? "";
            l.Visible = !string.IsNullOrEmpty(words);
        }

        /// <summary>Checks the form with the website's rules and puts the words under each box that is not right; true when
        /// it can be sent. Nothing is sent here (the screenshots call it too).</summary>
        internal bool CheckForm()
        {
            var problems = Typed().FieldProblems();
            foreach (var k in new[] { "first", "last", "company", "email", "phone" })
                FieldError(k, problems.TryGetValue(k, out var w) ? w : null);
            if (problems.Count == 0) return true;
            SetFormMessage(null);
            FirstBadBox()?.Focus();
            return false;
        }

        /// <summary>The words under the form's boxes now (for the screenshots' check).</summary>
        internal IDictionary<string, string> FieldErrors
        {
            get
            {
                var d = new Dictionary<string, string>();
                foreach (var kv in _fieldErrors) if (kv.Value.Visible) d[kv.Key] = kv.Value.Text;
                return d;
            }
        }

        /// <summary>The phone check screen at one of its steps, with plain words under it (null: none).</summary>
        internal void ShowPhoneCheck(PhoneStage stage, string message, bool bad = true)
        {
            if (stage == PhoneStage.Details) { ShowRegistrationForm(message); return; }
            Showing = RegisterScreen.PhoneCheck;
            _stage = stage;
            ShowPage(_phonePage, RegisterSteps.BarStep(RegisterScreen.PhoneCheck));
            bool code = stage == PhoneStage.Code;
            if (code) _number.Text = _signup?.Contact?.Phone ?? _number.Text;
            _phoneIntro.Text = code
                ? "Type the code from the text message. Once it is right, DeepCarve gives this computer its 30-day trial key and the download starts."
                : "Type the mobile number that gets the text message, then press Send code.";
            _number.ReadOnly = code;
            _number.TabStop = !code;
            _codeHeading.Visible = _codeRow.Visible = code;
            _phoneMessage.Text = message ?? "";
            _phoneMessage.ForeColor = bad ? Brand.Bad : Brand.Good;
            _phoneMessage.Visible = !string.IsNullOrEmpty(message);
            _waitWordsShown = false;
            _footNote.Text = "What you type here goes only to DeepCarve (" + TrialSite.Host + "). Message and data rates may apply.";
            if (code) Buttons("Confirm", () => _ = VerifyAsync(), "Cancel", Close);
            else Buttons("Send code", () => _ = SendAsync(), "Cancel", Close);
            AcceptButton = _primary;
            (code ? _code : _number).Focus();
            ApplyWait();
        }

        /// <summary>Takes the wait from the last answer (and its words, when they were the wait's).</summary>
        private void TakeWait(string words)
        {
            if (_signup == null || IsDisposed) return;
            _waitUntil = _signup.WaitUntilUtc;
            _waitLimit = _signup.WaitLimit;
            if (words != null && _signup.WaitSecondsLeft() > 0) _waitWordsShown = true;
            ApplyWait();
        }

        /// <summary>The label the wait's words go to: under the form, or under the phone check.</summary>
        private Label WaitLabel => Showing == RegisterScreen.Form ? _formMessage : _phoneMessage;

        /// <summary>
        /// The wait on screen (every second while it lasts): "Too many codes were sent. Try again in N minutes." (N rounded
        /// up; phone_changes: "You've changed the number too many times today ...", Send a new code for the same number
        /// still works), with Send a new code held back, and Use a different number and Send code for a new number. A code
        /// already texted can still be typed (Confirm): a wait that starts on Use a different number goes back to the code
        /// step (<see cref="StageForWait"/>). When it has passed: everything back, "You can send a new code now." ("You can
        /// use a different number now." after phone_changes).
        /// </summary>
        private void ApplyWait()
        {
            if (IsDisposed || Showing != RegisterScreen.PhoneCheck && Showing != RegisterScreen.Form) { _waitTimer.Stop(); return; }
            var left = _waitUntil == null ? 0 : (int)Math.Ceiling(Math.Max(0, (_waitUntil.Value - DateTime.UtcNow).TotalSeconds));
            var label = WaitLabel;
            if (left <= 0)
            {
                _waitTimer.Stop();
                _again.Enabled = _other.Enabled = true;
                if (!_phoneBusy) _primary.Enabled = true;
                if (_waitUntil != null && _waitWordsShown)
                {
                    label.Text = _waitLimit == "phone_changes" ? "You can use a different number now." : "You can send a new code now.";
                    label.ForeColor = Brand.Good;
                    label.Visible = true;
                    _waitWordsShown = false;
                }
                _waitUntil = null;
                return;
            }
            var changes = _waitLimit == "phone_changes";   // only a new number is held back; the same number is not
            _again.Enabled = changes;
            _other.Enabled = false;
            if (_stage != PhoneStage.Code) _primary.Enabled = changes && _stage == PhoneStage.Details;
            if (_waitWordsShown)
            {
                label.Text = TrialSignup.WaitWords(_waitLimit, left);
                label.ForeColor = Brand.Bad;
                label.Visible = true;
            }
            if (!_waitTimer.Enabled) _waitTimer.Start();
        }

        /// <summary>The step a wait is shown on (review 2026-12-11): a wait that starts on Use a different number (the code
        /// box hidden there) goes back to the code step, with the number the code was sent to, the code box, Confirm and
        /// (phone_changes) Send a new code, so the code already texted can still be typed. Any other step stays.</summary>
        internal static PhoneStage StageForWait(PhoneStage stage, bool codeSent) => stage == PhoneStage.NewNumber && codeSent ? PhoneStage.Code : stage;

        /// <summary>For the screenshots' check: whether Send a new code can be pressed now.</summary>
        internal bool NewCodeEnabled => _again.Enabled;
        /// <summary>For the screenshots' check: the step now, the code box shown, the number on the phone check.</summary>
        internal PhoneStage Stage => _stage;
        internal bool CodeBoxShown => _codeRow.Visible && _phonePage.Visible;
        internal string PhoneText => _number.Text;
        internal bool OtherNumberEnabled => _other.Enabled;
        /// <summary>For the screenshots' check: the words under the phone check, and under the form.</summary>
        internal string PhoneMessage => _phoneMessage.Visible ? _phoneMessage.Text : null;
        internal string FormMessage => _formMessage.Visible ? _formMessage.Text : null;
        /// <summary>For the screenshots' check: the words of the "not available" screen.</summary>
        internal string NotAvailableText => _notAvailableText.Text;

        /// <summary>The form's boxes as the screenshots fill them in (made-up words).</summary>
        internal void FillForm(string first, string last, string company, string email, string phone)
        {
            _first.Text = first ?? ""; _last.Text = last ?? ""; _company.Text = company ?? ""; _email.Text = email ?? ""; _phone.Text = phone ?? "";
        }

        /// <summary>For the screenshots only: the phone check after a code was sent to <paramref name="phone"/>.</summary>
        internal void ShowCodeSent(string phone, string code)
        {
            _number.Text = phone ?? "";
            _code.Text = code ?? "";
            ShowPhoneCheck(PhoneStage.Code, "A code was sent by text message to " + phone + ". " + TrialSignup.CodeWords, bad: false);
        }

        /// <summary>Words from the site for the form: a phone number that was not taken goes under the phone box, the rest
        /// under the form.</summary>
        private void ShowFormWords(string words)
        {
            if (words == TrialSignup.PhoneInvalidWords || words == TrialSignup.SmsFailedWords || words == TrialContact.PhoneWords)
            {
                ShowRegistrationForm(null);
                FieldError("phone", words);
                _phone.Focus();
                return;
            }
            foreach (var k in new[] { "first", "last", "email" })
                if (words == FieldWords(k)) { ShowRegistrationForm(null); FieldError(k, words); BoxFor(k).Focus(); return; }
            ShowRegistrationForm(words);
        }

        private static string FieldWords(string key) => key == "first" ? TrialContact.FirstNameWords : key == "last" ? TrialContact.LastNameWords : TrialContact.EmailWords;

        /// <summary>The end of the registration when the site (or the block list) says so: not available, or the help.</summary>
        private bool Ended(string words)
        {
            if (_signup.NotAvailable) { _phoneDone?.TrySetResult(new Registration { Done = false, NotAvailable = true, Message = TrialSignup.NotAvailableWords }); return true; }
            if (_signup.NeedsHelp) { _phoneDone?.TrySetResult(new Registration { Done = false, NeedsHelp = true, Message = words }); return true; }
            return false;
        }

        /// <summary>Send code: from the form (the first code, /api/trial/start) or from Use a different number (/phone).</summary>
        private async Task SendAsync()
        {
            if (_phoneBusy || _signup == null) return;
            var fromForm = _stage == PhoneStage.Details;
            if (fromForm && !CheckForm()) return;
            _phoneBusy = true;
            _primary.Enabled = false;
            string waitWords = null;
            try
            {
                var words = fromForm && !_signup.CodeSent ? await _signup.SendCodeAsync(Typed(), CancellationToken.None)
                                                          : await _signup.ChangeNumberAsync(fromForm ? _phone.Text : _number.Text, CancellationToken.None);
                if (IsDisposed) return;
                if (Ended(words)) return;
                if (words != null)
                {
                    if (fromForm) ShowFormWords(words);
                    else
                    {
                        // a wait that starts on Use a different number: back to the code step and the number the code went to
                        var stage = _signup.WaitSecondsLeft() > 0 ? StageForWait(_stage, _signup.CodeSent) : _stage;
                        ShowPhoneCheck(stage, words);
                    }
                    waitWords = words;
                    return;
                }
                _code.Text = "";
                ShowPhoneCheck(PhoneStage.Code, "A code was sent by text message to " + _signup.Contact.Phone + ". " + TrialSignup.CodeWords, bad: false);
            }
            finally { _phoneBusy = false; if (!IsDisposed) { _primary.Enabled = true; TakeWait(waitWords); } }
        }

        private async Task SendAgainAsync()
        {
            if (_phoneBusy || _signup == null || !_signup.CodeSent) return;
            _phoneBusy = true;
            string waitWords = null;
            try
            {
                var words = await _signup.SendAgainAsync(CancellationToken.None);
                if (IsDisposed) return;
                if (Ended(words)) return;
                ShowPhoneCheck(PhoneStage.Code, words ?? "A new code was sent to " + _signup.Contact.Phone + ".", bad: words != null);
                waitWords = words;
            }
            finally { _phoneBusy = false; if (!IsDisposed) TakeWait(waitWords); }
        }

        private async Task VerifyAsync()
        {
            if (_phoneBusy || _signup == null) return;
            _phoneBusy = true;
            _primary.Enabled = false;
            try
            {
                var words = await _signup.VerifyAsync(_code.Text, CancellationToken.None);
                if (IsDisposed) return;
                if (_signup.Refused != null) Say("The answer from DeepCarve was refused: " + _signup.Refused + ". Nothing was downloaded.");
                if (Ended(words)) return;
                if (words != null) { ShowPhoneCheck(PhoneStage.Code, words); return; }
                _phoneDone?.TrySetResult(KeyRegistration());
            }
            finally { _phoneBusy = false; if (!IsDisposed) _primary.Enabled = true; }
        }

        /// <summary>The key could not be had: nothing was downloaded; DeepCarve's phone and email, Try again and Close.</summary>
        internal void ShowHelp(string words, bool fromOpen = false)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => ShowHelp(words, fromOpen))); return; }
            Showing = RegisterScreen.Help;
            ShowPage(_helpPage, RegisterSteps.BarStep(RegisterScreen.Help), true);
            _helpText.Text = string.IsNullOrWhiteSpace(words) ? TrialSignup.HelpWords : words;
            _footNote.Text = "Setup version " + Brand.Version + ". Nothing was downloaded or installed.";
            _waitTimer.Stop();
            // open help (no key reserved): Try again re-runs /api/trial/open; otherwise it retries the download/key flow
            Buttons("Try again", fromOpen ? (Action)RetryOpen : () => { _signup = null; _waitUntil = null; StartFlow(); }, "Close", Close);
        }

        /// <summary>The trial is not available (owner, 2026-12-12: the block list, or the site's 403 not_available): the
        /// owner's words, Close only. No Try again, nothing downloaded; which rule matched is never said.</summary>
        internal void ShowNotAvailable(string words)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(ShowNotAvailable), words); return; }
            Showing = RegisterScreen.NotAvailable;
            ShowPage(_notAvailablePage, RegisterSteps.BarStep(RegisterScreen.NotAvailable), true);
            _notAvailableText.Text = TrialSignup.NotAvailableWords;
            _footNote.Text = "Setup version " + Brand.Version + ". Nothing was downloaded or installed.";
            _waitTimer.Stop();
            _waitUntil = null;
            Buttons("Close", Close, null, null);
            AcceptButton = _primary;
            ActiveControl = _primary;
        }

        /// <summary>After the install: the key (and its signed answer) where the add-on reads it. Words for the done page.</summary>
        private string KeepTrialKey()
        {
            if (_signup == null || !_signup.Done) return "";
            var why = _signup.Keep(TrialStore.DefaultFolder, DateTime.UtcNow);
            if (why != null) Say("The trial key could not be written to " + TrialStore.DefaultFolder + ": " + why);
            return Environment.NewLine + Environment.NewLine + "Your 30-day DeepCarve trial key is " + _signup.Key + "." +
                   (why == null ? " It is already in place: CorelDRAW will not ask for it." : " Type it into DeepCarve when CorelDRAW asks for it.");
        }
    }
}
#endif
