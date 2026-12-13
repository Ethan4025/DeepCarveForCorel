using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    public enum SubscriptionKind
    {
        /// <summary>Never signed in on this PC with this build.</summary>
        None,
        /// <summary>A deepcarve.online sign-in was confirmed within the offline days.</summary>
        Confirmed,
        /// <summary>Signed in before, but not confirmed for longer than the offline days and nothing says it ended
        /// (no internet): locked, nothing removed.</summary>
        Unconfirmed,
        /// <summary>Not confirmed for longer than the offline days and the last check said signed out.</summary>
        Lapsed,
    }

    /// <summary>
    /// The deepcarve.online sign-in as the trial gate sees it. Owner, 2026-12-11: "Inactive accounts do not allow sign in
    /// to deepcarve.online, only active subscribers can log in, if they log in with an account they are good." So a sign-in
    /// that deepcarve.online confirms (src\Shared\SessionCheck.cs) counts as an active subscription.
    ///
    /// Kept in subscription.dat in the license folder, protected with Windows DPAPI for this Windows user (so it can't be
    /// read, edited or copied to another PC or user). Holds { confirmedUtc, signedOutUtc, lastSeenUtc }.
    /// Honest limit: this is not a signed answer from deepcarve.online. Once deepcarve.online sends one (Subscription.cs,
    /// switched off today), that check takes over.
    /// </summary>
    internal sealed class SubscriptionMark
    {
        public const string FileName = "subscription.dat";
        public const int OfflineDays = 14;
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DeepCarve.License.Subscription.v1");

        private readonly string _folder;
        private readonly Func<DateTime> _now;
        private readonly object _gate = new object();

        public SubscriptionMark(string folder, Func<DateTime> utcNow)
        {
            _folder = folder;
            _now = utcNow ?? (() => DateTime.UtcNow);
        }

        public string FilePath => Path.Combine(_folder, FileName);
        private DateTime Now => DateTime.SpecifyKind(_now(), DateTimeKind.Utc);

        /// <summary>deepcarve.online confirmed a sign-in just now.</summary>
        public void Confirm() => Update(o => { o["confirmedUtc"] = SignedAnswer.Stamp(Now); o.Remove("signedOutUtc"); });

        /// <summary>A sign-in check reached deepcarve.online and it said signed out (or refused).</summary>
        public void SignedOut() => Update(o => { if (o["confirmedUtc"] != null) o["signedOutUtc"] = SignedAnswer.Stamp(Now); });

        public SubscriptionKind Evaluate()
        {
            var now = Now;
            lock (_gate)
            {
                var o = Read();
                if (o == null || !SignedAnswer.Time(o["confirmedUtc"], out var confirmed)) return SubscriptionKind.None;
                var lastSeen = confirmed;
                if (SignedAnswer.Time(o["lastSeenUtc"], out var ls) && ls > lastSeen) lastSeen = ls;
                if (now < lastSeen - TrialStore.ClockSlack) return SubscriptionKind.Unconfirmed;          // the clock was set back
                bool signedOut = SignedAnswer.Time(o["signedOutUtc"], out var so) && so >= confirmed;
                if (!signedOut && now <= confirmed.AddDays(OfflineDays))
                {
                    if (now > lastSeen + TimeSpan.FromMinutes(5)) { o["lastSeenUtc"] = SignedAnswer.Stamp(now); TryWrite(o); }
                    return SubscriptionKind.Confirmed;
                }
                if (now <= confirmed.AddDays(OfflineDays)) return SubscriptionKind.Unconfirmed;  // signed out, still in the days: sign in again
                return signedOut ? SubscriptionKind.Lapsed : SubscriptionKind.Unconfirmed;
            }
        }

        public void Forget()
        {
            lock (_gate) { if (File.Exists(FilePath)) File.Delete(FilePath); }
        }

        private void Update(Action<JObject> change)
        {
            lock (_gate)
            {
                var o = Read() ?? new JObject();
                change(o);
                o["lastSeenUtc"] = SignedAnswer.Stamp(Now);
                TryWrite(o);
            }
        }

        private JObject Read()
        {
            try
            {
                if (!File.Exists(FilePath) || new FileInfo(FilePath).Length > SignedAnswer.MaxBytes) return null;
                var plain = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser);
                return SignedAnswer.ReadJson(Encoding.UTF8.GetString(plain)) as JObject;
            }
            catch (Exception ex) when (ex is CryptographicException || ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                return null;
            }
        }

        private void TryWrite(JObject o)
        {
            try
            {
                Directory.CreateDirectory(_folder);
                var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(o.ToString(Formatting.None)), Entropy, DataProtectionScope.CurrentUser);
                var tmp = FilePath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                File.WriteAllBytes(tmp, data);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch (Exception ex) when (ex is CryptographicException || ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }
}
