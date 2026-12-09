using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// The DeepCarve subscription check (docs\DeepCarve_Subscription_And_Setup.md).
//
// At sign-in DeepCarve hands the add-on a small signed answer: { "payload": "<JSON text>", "signature": "<base64>" }.
// The signature is RSA-2048 / SHA-256 / PKCS#1 v1.5 over the exact UTF-8 bytes of the payload string, made with a
// private key only DeepCarve's server holds; the add-on checks it with the public key built in below. The last good
// answer is kept in %LOCALAPPDATA%\DeepCarveForCorel\license.json (not secret: never the token, a cookie, the password
// or the email), so the toolbars, the Tools docker and DeepCarve Files can check it without a sign-in of their own.
//
// SWITCHED OFF (2026-12-06, owner's decision): Enforced is false and the built-in key is empty. While off nothing here
// reads or writes a file, nothing is locked and no call is made (Allowed() is always true). The switch is a constant in
// the code on purpose: a setting in tools.json, the registry or any file would make the lock trivial to turn off.
// Turning it on later: put DeepCarve's public key (modulus and exponent, base64) into PublicKeyModulus/PublicKeyExponent,
// set Enforced = true, rebuild, run tools\check-build.ps1.
//
// This file is compiled into the add-on (DeepCarve.dll); DeepCarve Files uses it from there. Only .NET and Newtonsoft.

namespace DeepCarve.Shared
{
    /// <summary>The shop setup named in a signed answer.</summary>
    public sealed class LicenseSetup
    {
        /// <summary>The setup's version number as the site sent it (shown to the user).</summary>
        public string Version { get; internal set; }
        /// <summary>SHA-256 of the exact bytes of the setup file, 64 lowercase hex letters.</summary>
        public string Sha256 { get; internal set; }
        /// <summary>Where to download it (https, DeepCarve's API host only; checked by <see cref="SetupSync"/>).</summary>
        public string Url { get; internal set; }
    }

    /// <summary>A signed answer whose signature was checked: what DeepCarve said about the shop's subscription.</summary>
    public sealed class License
    {
        public string OrgId { get; internal set; }
        public string UserId { get; internal set; }
        public bool Active { get; internal set; }
        /// <summary>When the paid time runs out (UTC); null = no end date.</summary>
        public DateTime? Ends { get; internal set; }
        /// <summary>Days the tools keep working without a fresh check (14 when the answer does not say).</summary>
        public int OfflineDays { get; internal set; }
        public DateTime IssuedUtc { get; internal set; }
        public DateTime ExpiresUtc { get; internal set; }
        /// <summary>The shop setup the shop should use; null = none.</summary>
        public LicenseSetup Setup { get; internal set; }
        /// <summary>The signed payload text itself (to tell a new answer from the one kept).</summary>
        internal string Payload { get; set; }
        internal string Signature { get; set; }
    }

    /// <summary>What <see cref="Subscription.Accept"/> made of a signed answer.</summary>
    public sealed class LicenseResult
    {
        /// <summary>True when the answer was good and was kept (it may still say the subscription is not active).</summary>
        public bool Ok { get; internal set; }
        /// <summary>True when it was kept and differs from the answer kept before (a new signed answer).</summary>
        public bool IsNew { get; internal set; }
        /// <summary>Why it was refused, or why the tools are locked with it; null when all is well.</summary>
        public string Why { get; internal set; }
        public License License { get; internal set; }
        /// <summary>True when the tools may be used with it.</summary>
        public bool Allowed { get; internal set; }

        internal static LicenseResult Refused(string why) => new LicenseResult { Ok = false, Why = why };
        internal static LicenseResult Off => new LicenseResult { Ok = false, Allowed = true, Why = null };
    }

    /// <summary>
    /// The one place every DeepCarve tool asks "may the tools be used now?". See the file comment.
    /// </summary>
    public static class Subscription
    {
        // ---- THE SWITCH (code only; never a setting). See the file comment before changing. ----------------------
        /// <summary>False: the subscription lock is off (no calls, nothing locked, no setup download).</summary>
        public const bool Enforced = false;
        /// <summary>DeepCarve's public key: the RSA modulus (n) in standard base64 (a leading zero byte is allowed). Empty
        /// = no call is ever made; with <see cref="Enforced"/> on and no key every DeepCarve tool stays locked.</summary>
        internal const string PublicKeyModulus = "";
        /// <summary>DeepCarve's public key: the RSA exponent (e) in standard base64, usually "AQAB".</summary>
        internal const string PublicKeyExponent = "";

        /// <summary>The one sentence every locked DeepCarve tool shows.</summary>
        public const string Message = "Sign in to DeepCarve with an active subscription to use the DeepCarve tools.";
        /// <summary>Offline days when the signed answer does not say.</summary>
        public const int DefaultOfflineDays = 14;
        /// <summary>The API call that hands out the signed answer (after <c>ApiBase</c>, with the bearer token).</summary>
        public const string LicenseApiPath = "/addon/license";
        /// <summary>The field of the /api/auth/session answer that may carry the signed answer instead.</summary>
        public const string SessionField = "addonLicense";

        /// <summary>True only when <see cref="Enforced"/> is on and a public key is built in. The gate for every network
        /// call and the setup download: while false the sign-in code makes no new call and nothing is kept or applied.
        /// (The lock itself follows <see cref="IsEnforced"/>: on with no key, the tools stay locked.)</summary>
        public static bool IsOn => Enforced && HasKey;

        /// <summary><see cref="Enforced"/> as a property (so code after a check of it is not "unreachable" while it is
        /// false). True: the lock is on, whether or not a key is built in.</summary>
        public static bool IsEnforced => Enforced;

        /// <summary>True when both parts of the built-in public key are filled in.</summary>
        public static bool HasKey => PublicKeyModulus.Length > 0 && PublicKeyExponent.Length > 0;

        /// <summary>Raised when the kept signed answer changes in this program (accepted, or forgotten at sign-out), and
        /// when a check gives a different answer than the one before (the offline days ran out, or another program
        /// signed in or out: it sees the change at its next check, which reads the file). Can be on a background thread.</summary>
        public static event EventHandler Changed;

        /// <summary>Plain-words notes for the user from the sign-in checks ("Shop setup updated (version 7, December 6,
        /// 2026)." or why it could not be updated). Hosts that show notes listen to it.</summary>
        public static event EventHandler<string> Notice;

        /// <summary>%LOCALAPPDATA%\DeepCarveForCorel, where license.json and setup-applied.json are kept.</summary>
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel");

        private static LicenseStore _store;
        internal static LicenseStore Store
            => _store ?? (_store = new LicenseStore(Folder, () => DateTime.UtcNow, PublicKeyModulus, PublicKeyExponent));

        /// <summary>
        /// May the DeepCarve tools be used now? Always true while the lock is off (<see cref="Enforced"/> false). Otherwise
        /// false when no key is built in, and true only with a kept signed answer whose signature is good, that says
        /// active, has not run out, and whose offline days are not used up.
        /// <paramref name="why"/>: a short reason for the log when false (show <see cref="Message"/> to the user).
        /// </summary>
        public static bool Allowed(out string why)
        {
            why = null;
            if (!IsEnforced) return true;
            bool ok;
            if (!HasKey) { why = "The DeepCarve subscription key is missing from this build."; ok = false; }
            else
            {
                try { ok = Store.Evaluate(out why, out _); }
                catch (Exception ex) { why = "The DeepCarve sign-in on this PC could not be read (" + ex.GetType().Name + ")."; ok = false; }
            }
            // the answer changed since the last check (the offline days or the answer ran out, or another program signed in
            // or out): tell the listeners so the pages show or hide their "locked" note. Not on the first check.
            if (NoteAllowed(ok)) RaiseChanged();
            return ok;
        }

        // remembers the latest answer; true when it differs from the one before (not on the first one)
        private static bool NoteAllowed(bool ok)
        {
            int now = ok ? 1 : 2;
            int before = System.Threading.Interlocked.Exchange(ref _lastAllowed, now);
            return before != 0 && before != now;
        }

        // the last answer of Allowed(): 0 = not checked yet, 1 = allowed, 2 = locked
        private static int _lastAllowed;

        /// <summary><see cref="Allowed(out string)"/> without the reason.</summary>
        public static bool Allowed() => Allowed(out _);

        /// <summary>
        /// A signed answer arrived at sign-in: checks it (signature, the signed-in user and organization, run out, the PC
        /// clock) and keeps it when good. Does nothing while the lock is off. <paramref name="signedJson"/> is
        /// { "payload", "signature" } (or an object holding it as "addonLicense" / "license").
        /// </summary>
        public static LicenseResult Accept(string signedJson, string userId, string orgId)
        {
            if (!IsOn) return LicenseResult.Off;
            LicenseResult r;
            try { r = Store.Accept(signedJson, userId, orgId); }
            catch (Exception ex)
            {
                DeepCarve.Corel.Log.Write("subscription: the signed answer could not be kept: " + ex.GetType().Name);
                r = LicenseResult.Refused("The DeepCarve sign-in could not be saved on this PC. Sign in again, and if it keeps happening, restart the PC.");
            }
            // only when something changed: a new answer, or the tools lock or unlock with it (the session may hand the
            // same answer in on every sign-in check)
            if (r.Ok && (NoteAllowed(r.Allowed) | r.IsNew)) RaiseChanged();
            return r;
        }

        /// <summary>Forgets the kept signed answer (sign out). Does nothing while the lock is off.</summary>
        public static void Forget()
        {
            if (!IsOn) return;
            try { if (Store.Forget()) RaiseChanged(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>Forgets the kept answer when it is for another user or organization than the one now signed in.</summary>
        public static void ForgetIfOtherUser(string userId, string orgId)
        {
            if (!IsOn || string.IsNullOrEmpty(userId)) return;
            try
            {
                var kept = Store.Kept(out _);
                if (kept != null && !(SameId(kept.UserId, userId) && SameId(kept.OrgId, orgId)) && Store.Forget()) RaiseChanged();
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>True when a fresh signed answer should be asked for: none is kept, or the kept one is older than
        /// <paramref name="age"/>. Always false while the lock is off.</summary>
        public static bool NeedsRefresh(TimeSpan age)
        {
            if (!IsOn) return false;
            try { return Store.NeedsRefresh(age); } catch { return true; }
        }

        /// <summary>The kept signed answer when its signature is good (null otherwise, and always null while off).</summary>
        public static License Current
        {
            get
            {
                if (!IsOn) return null;
                try { return Store.Kept(out _); } catch { return null; }
            }
        }

        internal static void Tell(string note)
        {
            if (string.IsNullOrWhiteSpace(note)) return;
            try { Notice?.Invoke(null, note); } catch { /* a listener must not break the sign-in */ }
        }

        private static void RaiseChanged()
        {
            try { Changed?.Invoke(null, EventArgs.Empty); } catch { /* a listener must not break the sign-in */ }
        }

        internal static bool SameId(string a, string b)
            => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The kept signed answer and the checks, with the folder, the clock and the public key given in (the self-tests use
    /// a folder in %TEMP%, their own clock and a throw-away key). license.json holds:
    /// { "payload", "signature", "lastGoodUtc" (the last good check on this PC, only for NeedsRefresh: the offline days count from the signed issued time), "lastSeenUtc" (the latest time seen) }.
    /// </summary>
    internal sealed class LicenseStore
    {
        public const string FileName = "license.json";
        /// <summary>The PC clock may be this much behind the latest time seen (normal drift, a quick time sync).</summary>
        internal static readonly TimeSpan ClockSlack = TimeSpan.FromMinutes(10);
        /// <summary>The PC clock may be this much behind DeepCarve's "issued" time (server and PC clocks differ a little).</summary>
        internal static readonly TimeSpan IssuedSlack = TimeSpan.FromHours(1);
        private const int MaxFileBytes = 64 * 1024;

        private readonly string _folder;
        private readonly Func<DateTime> _utcNow;
        private readonly string _modulus, _exponent;
        private readonly object _gate = new object();

        public LicenseStore(string folder, Func<DateTime> utcNow, string modulusBase64, string exponentBase64)
        {
            _folder = folder;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _modulus = modulusBase64 ?? "";
            _exponent = exponentBase64 ?? "";
        }

        public string FilePath => Path.Combine(_folder, FileName);

        private DateTime Now => DateTime.SpecifyKind(_utcNow(), DateTimeKind.Utc);

        // ---- checking a signed answer ---------------------------------------------------------------------------

        /// <summary>Checks the signature and reads the payload. Null with <paramref name="why"/> when it is not good.</summary>
        public License Verify(string signedJson, out string why)
        {
            why = null;
            if (string.IsNullOrWhiteSpace(signedJson)) { why = "DeepCarve sent no subscription answer."; return null; }
            if (signedJson.Length > MaxFileBytes) { why = "DeepCarve's subscription answer is too big."; return null; }
            JObject o;
            try { o = ReadJson(signedJson) as JObject; } catch (JsonException) { o = null; }
            if (o == null) { why = "DeepCarve's subscription answer could not be read."; return null; }
            var inner = o[Subscription.SessionField] as JObject ?? o["license"] as JObject;
            if (inner != null && o["payload"] == null) o = inner;
            var payload = (o["payload"] as JValue)?.Value as string;
            var signature = (o["signature"] as JValue)?.Value as string;
            if (string.IsNullOrEmpty(payload) || string.IsNullOrEmpty(signature)) { why = "DeepCarve's subscription answer is not complete."; return null; }
            if (!SignatureGood(payload, signature)) { why = "DeepCarve's subscription answer did not pass its signature check."; return null; }

            JObject p;
            try { p = ReadJson(payload) as JObject; } catch (JsonException) { p = null; }
            if (p == null) { why = "DeepCarve's subscription answer could not be read."; return null; }
            var lic = new License { Payload = payload, Signature = signature };
            lic.OrgId = Text(p["orgId"]);
            lic.UserId = Text(p["userId"]);
            var sub = p["subscription"] as JObject;
            if (string.IsNullOrWhiteSpace(lic.OrgId) || string.IsNullOrWhiteSpace(lic.UserId) || sub == null ||
                !Time(p["issued"], out var issued) || !Time(p["expires"], out var expires))
            { why = "DeepCarve's subscription answer is missing a part."; return null; }
            lic.IssuedUtc = issued;
            lic.ExpiresUtc = expires;
            lic.Active = sub["active"]?.Type == JTokenType.Boolean && (bool)sub["active"];
            if (Time(sub["ends"], out var ends)) lic.Ends = ends;
            else if (sub["ends"] != null && sub["ends"].Type != JTokenType.Null) { why = "DeepCarve's subscription answer is missing a part."; return null; }
            int days = Subscription.DefaultOfflineDays;
            var od = p["offlineDays"];
            if (od != null && (od.Type == JTokenType.Integer || od.Type == JTokenType.Float))
                days = (int)Math.Max(0, Math.Min(365, Math.Floor((double)od)));
            lic.OfflineDays = days;
            if (p["setup"] is JObject s)
            {
                var sha = (Text(s["sha256"]) ?? "").Trim().ToLowerInvariant();
                var url = (Text(s["url"]) ?? "").Trim();
                if (sha.Length == 64 && IsHex(sha) && url.Length > 0)
                    lic.Setup = new LicenseSetup { Version = (Text(s["version"]) ?? "").Trim(), Sha256 = sha, Url = url };
            }
            return lic;
        }

        private bool SignatureGood(string payload, string signatureBase64)
        {
            byte[] sig, n, e;
            try
            {
                sig = Convert.FromBase64String(signatureBase64.Trim());
                n = Convert.FromBase64String(_modulus);
                e = Convert.FromBase64String(_exponent);
            }
            catch (FormatException) { return false; }
            n = StripLeadingZeros(n);                                    // DER / OpenSSL often adds one 0x00 byte
            e = StripLeadingZeros(e);
            if (n.Length < 256 || e.Length == 0) return false;           // RSA-2048 at least
            try
            {
                using (var rsa = new RSACng())
                {
                    rsa.ImportParameters(new RSAParameters { Modulus = n, Exponent = e });
                    return rsa.VerifyData(Encoding.UTF8.GetBytes(payload), sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                }
            }
            catch (CryptographicException) { return false; }
        }

        // ---- accepting one at sign-in ----------------------------------------------------------------------------

        public LicenseResult Accept(string signedJson, string userId, string orgId)
        {
            var lic = Verify(signedJson, out var why);
            if (lic == null) return LicenseResult.Refused(why);
            if (!Subscription.SameId(lic.UserId, userId) || !Subscription.SameId(lic.OrgId, orgId))
                return LicenseResult.Refused("DeepCarve's subscription answer is for another user or shop than the one signed in.");
            var now = Now;
            lock (_gate)
            {
                var state = ReadState();
                var kept = state == null ? null : Verify(state.ToString(Formatting.None), out _);
                // checked against the signed "issued" time only: a fresh answer from DeepCarve proves the real time, so a
                // PC whose clock was once ahead (a last-seen time in the future) can sign in again once its clock is right.
                // An older answer sent again is refused below; between sign-ins Evaluate checks the last-seen time.
                if (now < lic.IssuedUtc - IssuedSlack)
                    return LicenseResult.Refused("The PC clock is behind. Set the right date and time in Windows, then sign in again.");
                if (lic.ExpiresUtc <= lic.IssuedUtc || now >= lic.ExpiresUtc)
                    return LicenseResult.Refused("DeepCarve's subscription answer has run out. Sign in again.");
                // an older answer than the one kept (sent again) must not bring back a subscription that has ended
                if (kept != null && Subscription.SameId(kept.UserId, lic.UserId) && lic.IssuedUtc < kept.IssuedUtc)
                    return LicenseResult.Refused("DeepCarve's subscription answer is older than the one this PC already has.");

                bool isNew = kept == null || !string.Equals(kept.Payload, lic.Payload, StringComparison.Ordinal);
                // the same answer again soon after: the file is not written again
                var keptGood = StateTime(state, "lastGoodUtc");
                if (isNew || keptGood == null || keptGood.Value > now || now - keptGood.Value > TimeSpan.FromMinutes(5))
                    Write(lic, lastGood: now, lastSeen: Max(now, lic.IssuedUtc));
                var ok = Allows(lic, now, out var lockWhy);
                return new LicenseResult { Ok = true, IsNew = isNew, License = lic, Allowed = ok, Why = ok ? null : lockWhy };
            }
        }

        // ---- the check every tool run makes ----------------------------------------------------------------------

        /// <summary>True when the tools may be used now with the kept answer (see <see cref="Subscription.Allowed(out string)"/>).</summary>
        public bool Evaluate(out string why, out License lic)
        {
            var now = Now;
            lock (_gate)
            {
                var state = ReadState();
                if (state == null) { why = "No DeepCarve subscription answer is kept on this PC."; lic = null; return false; }
                lic = Verify(state.ToString(Formatting.None), out why);
                if (lic == null) return false;
                var lastSeen = LatestSeen(state, lic);
                if (now < lastSeen - ClockSlack)
                { why = "The PC clock was set back. Set the right date and time in Windows, then sign in again."; return false; }
                if (!Allows(lic, now, out why)) return false;
                // remember the latest time seen (not on every tool run: at most every few minutes)
                if (now > lastSeen + TimeSpan.FromMinutes(5))
                {
                    try { state["lastSeenUtc"] = Stamp(now); WriteText(state.ToString(Formatting.Indented)); }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                return true;
            }
        }

        // the offline days count from the signed "issued" time only (lastGoodUtc in the file is not signed, so editing it
        // must not stretch them); a fresh check always brings a new "issued"
        private static bool Allows(License lic, DateTime now, out string why)
        {
            why = null;
            if (now >= lic.ExpiresUtc) { why = "DeepCarve's subscription answer has run out. Sign in again."; return false; }
            if (!lic.Active) { why = "The shop's DeepCarve subscription is not active."; return false; }
            if (lic.Ends.HasValue && now >= lic.Ends.Value) { why = "The shop's DeepCarve subscription has ended."; return false; }
            if (now > lic.IssuedUtc.AddDays(lic.OfflineDays))
            {
                why = "DeepCarve has not been checked for more than " + lic.OfflineDays.ToString(CultureInfo.InvariantCulture) +
                      " days. Connect to the internet and sign in.";
                return false;
            }
            return true;
        }

        // ---- the file -------------------------------------------------------------------------------------------

        /// <summary>The kept answer when its signature is good, else null.</summary>
        public License Kept(out JObject state)
        {
            lock (_gate)
            {
                state = ReadState();
                return state == null ? null : Verify(state.ToString(Formatting.None), out _);
            }
        }

        public bool NeedsRefresh(TimeSpan age)
        {
            var kept = Kept(out var state);
            if (kept == null) return true;
            var lastGood = StateTime(state, "lastGoodUtc");
            return lastGood == null || Now - lastGood.Value >= age || Now < lastGood.Value - ClockSlack;
        }

        /// <summary>Deletes the kept answer. True when there was one.</summary>
        public bool Forget()
        {
            lock (_gate)
            {
                if (!File.Exists(FilePath)) return false;
                File.Delete(FilePath);
                return true;
            }
        }

        private JObject ReadState()
        {
            var path = FilePath;
            if (!File.Exists(path)) return null;
            try
            {
                if (new FileInfo(path).Length > MaxFileBytes) return null;
                return ReadJson(File.ReadAllText(path, Encoding.UTF8)) as JObject;
            }
            catch (JsonException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private void Write(License lic, DateTime lastGood, DateTime lastSeen)
        {
            var o = new JObject
            {
                ["payload"] = lic.Payload,
                ["signature"] = lic.Signature,
                ["lastGoodUtc"] = Stamp(lastGood),
                ["lastSeenUtc"] = Stamp(lastSeen),
            };
            WriteText(o.ToString(Formatting.Indented));
        }

        private void WriteText(string text)
        {
            Directory.CreateDirectory(_folder);
            ReplaceFile(FilePath, text);
        }

        // the latest time this PC has seen: the kept times and the kept answer's issued time
        private static DateTime LatestSeen(JObject state, License kept)
        {
            var t = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);          // "nothing seen yet" (MinValue minus the slack would overflow)
            if (state != null)
            {
                var a = StateTime(state, "lastSeenUtc"); if (a.HasValue) t = Max(t, a.Value);
                var b = StateTime(state, "lastGoodUtc"); if (b.HasValue) t = Max(t, b.Value);
            }
            if (kept != null) t = Max(t, kept.IssuedUtc);
            return t;
        }

        private static DateTime? StateTime(JObject state, string name) => Time(state?[name], out var t) ? t : (DateTime?)null;

        // ---- small helpers --------------------------------------------------------------------------------------

        internal static JToken ReadJson(string text)
        {
            using (var reader = new JsonTextReader(new StringReader(text ?? "")) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 })
                return JToken.ReadFrom(reader);
        }

        private static string Text(JToken t)
            => t == null || t.Type == JTokenType.Null || t is JContainer ? null : Convert.ToString(((JValue)t).Value, CultureInfo.InvariantCulture);

        internal static bool Time(JToken t, out DateTime utc)
        {
            utc = default(DateTime);
            var s = t?.Type == JTokenType.String ? (string)t : null;
            if (string.IsNullOrWhiteSpace(s)) return false;
            if (!DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)) return false;
            if (d.Year < 2001 || d.Year > 9000) return false;                    // keeps the slack and day sums in range
            utc = DateTime.SpecifyKind(d, DateTimeKind.Utc);
            return true;
        }

        internal static string Stamp(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture);

        private static DateTime Max(DateTime a, DateTime b) => a >= b ? a : b;

        internal static byte[] StripLeadingZeros(byte[] b)
        {
            int i = 0;
            while (i < b.Length - 1 && b[i] == 0) i++;
            if (i == 0) return b;
            var r = new byte[b.Length - i];
            Array.Copy(b, i, r, 0, r.Length);
            return r;
        }

        /// <summary>Writes a file through a temp file of its own name (two programs may write at once), with a few short
        /// tries when the other program has the file open.</summary>
        internal static void ReplaceFile(string path, string text)
        {
            var tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        if (File.Exists(path)) File.Replace(tmp, path, null);
                        else File.Move(tmp, path);
                        return;
                    }
                    catch (IOException) when (attempt < 4) { System.Threading.Thread.Sleep(50 * (attempt + 1)); }
                }
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        private static bool IsHex(string s)
        {
            foreach (var c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }
    }
}
