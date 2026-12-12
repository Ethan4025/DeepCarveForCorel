#if DEEPCARVE_TRIAL
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeepCarve.Licensing;
using DeepCarve.Shared;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Setup
{
    /// <summary>The steps of the phone check (for the screenshots).</summary>
    internal enum PhoneStage { Details, Code, NewNumber }

    /// <summary>
    /// The registration setup's trial start (Trial edition only; owner, 2026-12-11: "after filling out the form the phone
    /// number they entered should go to twillo to send a code to, and the code from twillo should then authenticate the
    /// phone number from the form with a 4 digit number, if the phone number can not recieve a test then they should be
    /// allowed to go back and set a new phone number ... after they have set their phone number the download will start
    /// and the license key for the demo version will be applied"):
    ///   after HubSpot says the form went in: "Check your phone number", with what was typed into the form (when the form
    ///   page could read it; else typed here), Send code; deepcarve.design texts a code (4 digits asked of Twilio; setup takes 4 to 10, as the website does; setup has
    ///   no Twilio or HubSpot credentials) and gives this computer its trial key once the code is right (TrialSignup,
    ///   src\Licensing\TrialStart.cs). A wrong code says the tries left (3 per code); Send a new code (same number);
    ///   Use a different number (the website adds it to HubSpot). This PC already had its trial (trial_used): the help
    ///   screen, no second 30 days.
    ///   No key (no internet, the website closed or refused, one computer per key): nothing is downloaded, the help screen
    ///   "Contact DeepCarve: 330 222 8060, support@deepcarve.online" with Try again and Close.
    ///   After the install: the key and its signed answer are written to Documents\DeepCarve\License (TrialStore), where
    ///   the add-on reads them, so CorelDRAW never asks for a key.
    /// What was typed is kept in memory only and sent only to deepcarve.design (or, for the tests, a server on this PC
    /// given with --trial-site).
    /// </summary>
    internal sealed partial class RegisterForm
    {
        private TableLayoutPanel _phonePage, _helpPage;
        private readonly TextBox _first = Box(), _last = Box(), _company = Box(), _email = Box(), _phone = Box();
        private readonly TextBox _code = new TextBox { MaxLength = TrialSignup.CodeMaxDigits, Width = 150, Font = Brand.Strong(14f), TextAlign = HorizontalAlignment.Center, Margin = new Padding(0, 2, 0, 8) };
        private readonly Label _codeHeading = Heading("Code from the text message");
        private readonly FlowLayoutPanel _codeRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
        private readonly LinkLabel _again = new LinkLabel { Text = TrialSignup.NewCodeLink, AutoSize = true, Margin = new Padding(18, 12, 0, 0) };
        private readonly LinkLabel _other = new LinkLabel { Text = "Use a different number", AutoSize = true, Margin = new Padding(18, 12, 0, 0) };
        private readonly Label _phoneIntro = Para(""), _phoneMessage = Para("");
        private readonly Label _helpText = Para(TrialSignup.HelpWords);
        private TaskCompletionSource<Registration> _phoneDone;
        private TrialSignup _signup;
        private PhoneStage _stage;
        private bool _phoneBusy;
        /// <summary>429 too_many_codes with a retryAfter up to an hour (TrialSignup.WaitUntilUtc): the phone check stays,
        /// says the minutes left (counted down once a second) and holds back the sends the wait is for.</summary>
        private readonly System.Windows.Forms.Timer _waitTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        private DateTime? _waitUntil;
        private string _waitLimit;
        private bool _waitWordsShown;
        /// <summary>What the form page passed on (only first name, last name, company, phone and email; memory only).</summary>
        private readonly Dictionary<string, string> _formFields = new Dictionary<string, string>();

        private static TextBox Box() => new TextBox { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 12, 10) };

        /// <summary>The trial start's address: deepcarve.design, or a server on this PC given with --trial-site (tests).</summary>
        internal static string TrialBase => TrialSite.Pick(TrialSite.FromArgs(Environment.GetCommandLineArgs()));

        private IEnumerable<Control> MakeTrialPages()
        {
            var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            void Field(string label, TextBox box, int col, int row, int span = 1)
            {
                var l = new Label { Text = label, AutoSize = true, ForeColor = Brand.Ink, Margin = new Padding(0, 2, 0, 0) };
                grid.Controls.Add(l, col, row * 2);
                grid.Controls.Add(box, col, row * 2 + 1);
                if (span > 1) { grid.SetColumnSpan(l, span); grid.SetColumnSpan(box, span); }
            }
            Field("First name", _first, 0, 0);
            Field("Last name", _last, 1, 0);
            Field("Company name", _company, 0, 1, 2);
            Field("Email", _email, 0, 2, 2);
            Field("Mobile phone number (it gets the text message)", _phone, 0, 3, 2);
            _codeRow.Controls.Add(_code);
            _codeRow.Controls.Add(_again);
            _codeRow.Controls.Add(_other);
            _code.KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
            _waitTimer.Tick += (s, e) => ApplyWait();
            FormClosed += (s, e) => _waitTimer.Stop();
            _again.LinkClicked += (s, e) => { if (!_picture) _ = SendAgainAsync(); };
            _other.LinkClicked += (s, e) => { if (!_picture) ShowPhoneCheck(PhoneStage.NewNumber, "Type the number that can get text messages, then press Send code."); };
            _phoneIntro.Text = "DeepCarve texts a code to your phone. Once the code is typed here, deepcarve.design gives this " +
                               "computer its 30-day trial key, and the download starts.";
            _phonePage = Page(Title("Check your phone number"), _phoneIntro, grid, _codeHeading, _codeRow, _phoneMessage);

            var phone = new Label { Text = LicenseWords.Phone, Font = Brand.Strong(17f), ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
            var email = new Label { Text = LicenseWords.Email, Font = Brand.Strong(17f), ForeColor = Brand.Ink, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
            _helpPage = Page(Title("Contact DeepCarve"), _helpText, Heading("Phone"), phone, Heading("Email"), email);
            return new Control[] { _phonePage, _helpPage };
        }

        /// <summary>A "fields|{...}" line of the form page: only the five fields, kept in memory for the phone check.</summary>
        private void OnFields(string json)
        {
            try
            {
                if (!(JToken.Parse(json) is JObject o)) return;
                foreach (var name in new[] { "firstname", "lastname", "company", "phone", "email" })
                    if (o[name] != null && o[name].Type == JTokenType.String) _formFields[name] = ((string)o[name]).Trim();
            }
            catch (Newtonsoft.Json.JsonException) { return; }
            // a phone check already on screen and not yet sent: its empty boxes get what the form had
            if (Showing == RegisterScreen.PhoneCheck && _stage == PhoneStage.Details) FillFromForm();
        }

        /// <summary>What the form page passed on (for the screenshots' check).</summary>
        internal IReadOnlyDictionary<string, string> FormFields => _formFields;

        private void FillFromForm()
        {
            void Put(TextBox b, string key) { if (b.Text.Trim().Length == 0 && _formFields.TryGetValue(key, out var v)) b.Text = v; }
            Put(_first, "firstname"); Put(_last, "lastname"); Put(_company, "company"); Put(_email, "email"); Put(_phone, "phone");
        }

        private TrialContact Typed() => new TrialContact { FirstName = _first.Text, LastName = _last.Text, Company = _company.Text, Email = _email.Text, Phone = _phone.Text };

        /// <summary>The phone check until the key is had (Done, with the download link when the website gave one) or the
        /// help screen is needed (NeedsHelp: nothing downloads). The key had once in this run is kept for Try again.</summary>
        private Task<Registration> AskPhoneAsync()
        {
            if (_signup != null && _signup.Done) return Task.FromResult(KeyRegistration());
            _signup = new TrialSignup(new TrialStartClient(WebSetup.Http, TrialBase), MachineId.Current(), Brand.Version);
            _phoneDone = new TaskCompletionSource<Registration>(TaskCreationOptions.RunContinuationsAsynchronously);
            FillFromForm();
            ShowPhoneCheck(PhoneStage.Details, null);
            return _phoneDone.Task;
        }

        /// <summary>The key is had: the website's link, the only download (checked by size and SHA-256, redirects https
        /// only, the trial gate required; no link: the help screen; TrialSignup.ToRegistration).</summary>
        private Registration KeyRegistration() => _signup.ToRegistration(LinkReleaseSource.MakeHttp());

        /// <summary>The phone check screen at one of its steps, with plain words under it (null: none).</summary>
        internal void ShowPhoneCheck(PhoneStage stage, string message, bool bad = true)
        {
            Showing = RegisterScreen.PhoneCheck;
            _stage = stage;
            ShowPage(_phonePage, RegisterSteps.BarStep(RegisterScreen.PhoneCheck));
            bool code = stage == PhoneStage.Code;
            foreach (var b in new[] { _first, _last, _company, _email }) b.ReadOnly = stage != PhoneStage.Details;
            _phone.ReadOnly = code;
            _codeHeading.Visible = _codeRow.Visible = code;
            _phoneMessage.Text = message ?? "";
            _phoneMessage.ForeColor = bad ? Brand.Bad : Brand.Good;
            _phoneMessage.Visible = !string.IsNullOrEmpty(message);
            _waitWordsShown = false;
            _footNote.Text = "What you type here goes only to deepcarve.design. Message and data rates may apply.";
            if (code) Buttons("Confirm", () => _ = VerifyAsync(), "Cancel", Close);
            else Buttons("Send code", () => _ = SendAsync(), "Cancel", Close);
            (code ? _code : stage == PhoneStage.NewNumber ? _phone : _first.Text.Length == 0 ? _first : _phone).Focus();
            ApplyWait();
        }

        /// <summary>Takes the wait from the phone check's last answer (and its words, when they were the wait's).</summary>
        private void TakeWait(string words)
        {
            if (_signup == null || IsDisposed) return;
            _waitUntil = _signup.WaitUntilUtc;
            _waitLimit = _signup.WaitLimit;
            if (words != null && _signup.WaitSecondsLeft() > 0) _waitWordsShown = true;
            ApplyWait();
        }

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
            if (IsDisposed || Showing != RegisterScreen.PhoneCheck) { _waitTimer.Stop(); return; }
            var left = _waitUntil == null ? 0 : (int)Math.Ceiling(Math.Max(0, (_waitUntil.Value - DateTime.UtcNow).TotalSeconds));
            if (left <= 0)
            {
                _waitTimer.Stop();
                _again.Enabled = _other.Enabled = true;
                if (!_phoneBusy) _primary.Enabled = true;
                if (_waitUntil != null && _waitWordsShown)
                {
                    _phoneMessage.Text = _waitLimit == "phone_changes" ? "You can use a different number now." : "You can send a new code now.";
                    _phoneMessage.ForeColor = Brand.Good;
                    _phoneMessage.Visible = true;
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
                _phoneMessage.Text = TrialSignup.WaitWords(_waitLimit, left);
                _phoneMessage.ForeColor = Brand.Bad;
                _phoneMessage.Visible = true;
            }
            if (!_waitTimer.Enabled) _waitTimer.Start();
        }

        /// <summary>The step a wait is shown on (review 2026-12-11): a wait that starts on Use a different number (the code
        /// box hidden there) goes back to the code step, with the number the code was sent to, the code box, Confirm and
        /// (phone_changes) Send a new code, so the code already texted can still be typed. Any other step stays.</summary>
        internal static PhoneStage StageForWait(PhoneStage stage, bool codeSent) => stage == PhoneStage.NewNumber && codeSent ? PhoneStage.Code : stage;

        /// <summary>For the screenshots only: the phone check after 429 too_many_codes with this retryAfter (seconds), the
        /// answer to a send from the step <paramref name="from"/> (Use a different number: back to the code step and the
        /// number the code went to, <paramref name="codePhone"/>).</summary>
        internal void ShowTooManyCodes(string limit, int seconds, PhoneStage from = PhoneStage.Code, string codePhone = null)
        {
            var stage = StageForWait(from, true);
            if (stage != from && codePhone != null) _phone.Text = codePhone;
            ShowPhoneCheck(stage, null);
            _waitUntil = DateTime.UtcNow.AddSeconds(seconds);
            _waitLimit = limit;
            _waitWordsShown = true;
            ApplyWait();
        }

        /// <summary>For the screenshots' check: whether Send a new code can be pressed now.</summary>
        internal bool NewCodeEnabled => _again.Enabled;

        /// <summary>For the screenshots' check: the phone check's step now, the code box shown, the number box, and whether
        /// Use a different number can be pressed.</summary>
        internal PhoneStage Stage => _stage;
        internal bool CodeBoxShown => _codeRow.Visible;
        internal string PhoneText => _phone.Text;
        internal bool OtherNumberEnabled => _other.Enabled;

        /// <summary>For the screenshots' check: the words under the phone check.</summary>
        internal string PhoneMessage => _phoneMessage.Visible ? _phoneMessage.Text : null;

        /// <summary>The fields as the screenshots fill them in (made-up words), and the code box.</summary>
        internal void FillPhoneCheck(string first, string last, string company, string email, string phone, string code)
        {
            _first.Text = first; _last.Text = last; _company.Text = company; _email.Text = email; _phone.Text = phone; _code.Text = code ?? "";
        }

        private async Task SendAsync()
        {
            if (_phoneBusy || _signup == null) return;
            _phoneBusy = true;
            _primary.Enabled = false;
            string waitWords = null;
            try
            {
                var wasSent = _signup.CodeSent;
                var words = wasSent ? await _signup.ChangeNumberAsync(_phone.Text, CancellationToken.None)
                                    : await _signup.SendCodeAsync(Typed(), CancellationToken.None);
                if (IsDisposed) return;
                if (_signup.NeedsHelp) { _phoneDone?.TrySetResult(new Registration { Done = false, NeedsHelp = true, Message = words }); return; }
                if (words != null)
                {
                    // a wait that starts on Use a different number: back to the code step and the number the code went to
                    var stage = _signup.WaitSecondsLeft() > 0 ? StageForWait(_stage, _signup.CodeSent) : _stage;
                    if (stage != _stage) _phone.Text = _signup.Contact.Phone;
                    ShowPhoneCheck(stage, words);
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
                if (_signup.NeedsHelp) { _phoneDone?.TrySetResult(new Registration { Done = false, NeedsHelp = true, Message = words }); return; }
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
                if (_signup.Refused != null) Say("The answer from deepcarve.design was refused: " + _signup.Refused + ". Nothing was downloaded.");
                if (_signup.NeedsHelp) { _phoneDone?.TrySetResult(new Registration { Done = false, NeedsHelp = true, Message = words }); return; }
                if (words != null) { ShowPhoneCheck(PhoneStage.Code, words); return; }
                _phoneDone?.TrySetResult(KeyRegistration());
            }
            finally { _phoneBusy = false; if (!IsDisposed) _primary.Enabled = true; }
        }

        /// <summary>The key could not be had: nothing was downloaded; DeepCarve's phone and email, Try again and Close.</summary>
        internal void ShowHelp(string words)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(ShowHelp), words); return; }
            Showing = RegisterScreen.Help;
            ShowPage(_helpPage, RegisterSteps.BarStep(RegisterScreen.Help), true);
            _helpText.Text = string.IsNullOrWhiteSpace(words) ? TrialSignup.HelpWords : words;
            _footNote.Text = "Setup version " + Brand.Version + ". Nothing was downloaded or installed.";
            _waitTimer.Stop();
            Buttons("Try again", () => { _signup = null; _waitUntil = null; StartFlow(); }, "Close", Close);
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
