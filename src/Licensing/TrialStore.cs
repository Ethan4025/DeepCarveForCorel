using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    /// <summary>A signed trial answer whose signature, kind, key and computer were checked.</summary>
    public sealed class TrialAnswer
    {
        public string Key { get; internal set; }
        public string MachineId { get; internal set; }
        public bool Active { get; internal set; }
        /// <summary>When the 30 days end (UTC).</summary>
        public DateTime Ends { get; internal set; }
        public int OfflineDays { get; internal set; }
        public DateTime IssuedUtc { get; internal set; }
        public DateTime ExpiresUtc { get; internal set; }
        internal string Payload { get; set; }
        internal string Signature { get; set; }
    }

    /// <summary>What the kept trial answer allows now.</summary>
    public enum TrialKind
    {
        /// <summary>No good answer is kept (never activated, or the file was changed by hand): ask for the key.</summary>
        None,
        /// <summary>The trial runs.</summary>
        Active,
        /// <summary>The 30 days are not over (by this PC's clock), but the answer ran out without a check-in: connect to the internet.</summary>
        Offline,
        /// <summary>The 30 days are over by this PC's clock against the signed end date (online or offline), a signed answer said
        /// not active, or deepcarve.design said the key ended or was stopped. The only kind that removes the files.</summary>
        Ended,
        /// <summary>The PC clock was set back.</summary>
        ClockBack,
        /// <summary>The PC clock was over a day ahead of the website when deepcarve.design gave the kept answer, and that answer
        /// ran out or the 30 days look over: the clock is wrong (a lock only, never a removal).</summary>
        ClockAhead,
    }

    public sealed class TrialStatus
    {
        public TrialKind Kind { get; internal set; }
        public TrialAnswer Answer { get; internal set; }
        /// <summary>The key kept on this PC (also when no answer is kept yet).</summary>
        public string Key { get; internal set; }
        /// <summary>A short reason, for the log.</summary>
        public string Why { get; internal set; }
    }

    /// <summary>
    /// The kept trial answer: trial.json in the license folder, with the folder, the clock, the public key and this PC's
    /// id given in (the self-tests use a temp folder, their own clock, a throw-away key and a made-up PC). The file holds
    /// { key, payload, signature, acceptedUtc, lastCheckUtc, lastSeenUtc, notBeforeUtc, server, serverUtc }; only payload and
    /// signature are trusted. "server" is what deepcarve.design said last ("expired" / "revoked"): editing it can only lock the trial.
    /// Once this PC's clock reaches the signed end of the 30 days the trial is Ended (files removed), online or offline,
    /// unless the clock was proven ahead when the answer came in (ClockAhead, a lock); before then a run-out answer only locks.
    /// The *Utc stamps are this PC's clock; the answer's issued time is the website's, so it gets IssuedSlack, not ClockSlack.
    /// </summary>
    internal sealed class TrialStore
    {
        public const string FileName = "trial.json";
        /// <summary>Where the add-on's trial gate keeps trial.json (and restore.json): Documents\DeepCarve\License. The
        /// registration setup writes the key here too, so the add-on never asks for it (TrialSignup.Keep).</summary>
        public static string DefaultFolder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DeepCarve", "License");
        internal static readonly TimeSpan ClockSlack = TimeSpan.FromMinutes(10);
        internal static readonly TimeSpan IssuedSlack = TimeSpan.FromHours(1);
        /// <summary>How far ahead of the website's issued time this PC's clock may be when an answer comes in before a
        /// run-out answer or a passed end date is taken for a wrong clock (ClockAhead, a lock) rather than for no check-in
        /// (Offline) or the end of the 30 days (Ended).</summary>
        internal static readonly TimeSpan AheadSlack = TimeSpan.FromDays(1);

        private readonly string _folder;
        private readonly Func<DateTime> _now;
        private readonly string _modulus, _exponent, _machineId;
        private readonly object _gate = new object();

        public TrialStore(string folder, Func<DateTime> utcNow, string modulus, string exponent, string machineId)
        {
            _folder = folder;
            _now = utcNow ?? (() => DateTime.UtcNow);
            _modulus = modulus ?? "";
            _exponent = exponent ?? "";
            _machineId = machineId ?? "";
        }

        public string FilePath => Path.Combine(_folder, FileName);
        private DateTime Now => DateTime.SpecifyKind(_now(), DateTimeKind.Utc);

        /// <summary>Checks the signature and every field. Null with <paramref name="why"/> when it is not good.</summary>
        public TrialAnswer Verify(string payload, string signature, string expectedKey, out string why)
        {
            why = null;
            if (!SignedAnswer.Good(payload, signature, _modulus, _exponent)) { why = "the trial answer did not pass its signature check"; return null; }
            JObject p;
            try { p = SignedAnswer.ReadJson(payload) as JObject; } catch (JsonException) { p = null; }
            if (p == null) { why = "the trial answer could not be read"; return null; }
            if (!string.Equals(SignedAnswer.Text(p["kind"]), "trial", StringComparison.Ordinal)) { why = "the answer is not a trial answer"; return null; }
            var a = new TrialAnswer { Payload = payload, Signature = signature };
            a.Key = SignedAnswer.Text(p["licenseKey"]);
            a.MachineId = SignedAnswer.Text(p["machineId"]);
            if (!string.Equals(a.Key, expectedKey, StringComparison.Ordinal)) { why = "the trial answer is for another key"; return null; }
            if (!string.Equals(a.MachineId, _machineId, StringComparison.Ordinal)) { why = "the trial answer is for another computer"; return null; }
            var sub = p["subscription"] as JObject;
            if (sub == null || !SignedAnswer.Time(sub["ends"], out var ends) ||
                !SignedAnswer.Time(p["issued"], out var issued) || !SignedAnswer.Time(p["expires"], out var expires))
            { why = "the trial answer is missing a part"; return null; }
            a.Ends = ends;
            a.IssuedUtc = issued;
            a.ExpiresUtc = expires;
            a.Active = sub["active"]?.Type == JTokenType.Boolean && (bool)sub["active"];
            int days = 7;
            var od = p["offlineDays"];
            if (od != null && (od.Type == JTokenType.Integer || od.Type == JTokenType.Float))
                days = (int)Math.Max(0, Math.Min(60, Math.Floor((double)od)));
            a.OfflineDays = days;
            return a;
        }

        /// <summary>
        /// A fresh answer from deepcarve.design for <paramref name="key"/>: checked and kept when good. Null with
        /// <paramref name="why"/> (for the log) when refused; the answer kept before stays.
        /// </summary>
        public TrialAnswer Accept(string signedJson, string key, out string why)
        {
            if (!SignedAnswer.Split(signedJson, out var payload, out var signature)) { why = "the trial answer is not complete"; return null; }
            var a = Verify(payload, signature, key, out why);
            if (a == null) return null;
            var now = Now;
            lock (_gate)
            {
                if (now < a.IssuedUtc - IssuedSlack) { why = "the PC clock is behind"; return null; }
                if (a.ExpiresUtc <= a.IssuedUtc) { why = "the trial answer runs out before it was made"; return null; }
                var state = SignedAnswer.ReadFile(FilePath);
                var kept = KeptAnswer(state);
                if (kept != null && string.Equals(kept.Key, a.Key, StringComparison.Ordinal) && a.IssuedUtc < kept.IssuedUtc)
                { why = "the trial answer is older than the one kept"; return null; }
                Write(new JObject
                {
                    ["key"] = key,
                    ["payload"] = payload,
                    ["signature"] = signature,
                    // this PC's clock only: a clock up to IssuedSlack behind the website is accepted above, so lastSeenUtc
                    // must not be the website's issued time (Evaluate would then see a clock set back)
                    ["acceptedUtc"] = SignedAnswer.Stamp(now),
                    ["lastCheckUtc"] = SignedAnswer.Stamp(now),
                    ["lastSeenUtc"] = SignedAnswer.Stamp(now),
                });
                return a;
            }
        }

        /// <summary>Keeps the key that was typed (before the first answer, so a later start can try again).</summary>
        public void KeepKey(string key)
        {
            lock (_gate)
            {
                var state = SignedAnswer.ReadFile(FilePath) ?? new JObject();
                if (string.Equals(SignedAnswer.Text(state["key"]), key, StringComparison.Ordinal)) return;
                Write(new JObject { ["key"] = key });            // another key: the old answer and notes go
            }
        }

        /// <summary>deepcarve.design said "expired" or "revoked" for the kept key: the trial is over on this PC.</summary>
        public void NoteServer(string error)
        {
            lock (_gate)
            {
                var state = SignedAnswer.ReadFile(FilePath);
                if (state == null) return;
                state["server"] = error;
                state["serverUtc"] = SignedAnswer.Stamp(Now);
                state["lastCheckUtc"] = SignedAnswer.Stamp(Now);
                Write(state);
            }
        }

        /// <summary>A check-in that got no new answer (no internet, slow down) still counts as "asked" for the 6 hours.
        /// <paramref name="retryAfter"/>: the website's slow_down retryAfter: no check-in before then, not even the one at
        /// CorelDRAW's start (the kept answer is used meanwhile).</summary>
        public void NoteAsked(TimeSpan? retryAfter = null)
        {
            lock (_gate)
            {
                var state = SignedAnswer.ReadFile(FilePath);
                if (state == null) return;
                state["lastCheckUtc"] = SignedAnswer.Stamp(Now);
                if (retryAfter.HasValue && retryAfter.Value > TimeSpan.Zero) state["notBeforeUtc"] = SignedAnswer.Stamp(Now + retryAfter.Value);
                else state.Remove("notBeforeUtc");
                Write(state);
            }
        }

        /// <summary>True while the website's slow_down retryAfter has not passed (a time more than a day ahead, as after a
        /// clock set back, is not trusted: it never holds check-ins back for longer than a day).</summary>
        public bool HeldBack()
        {
            lock (_gate)
            {
                var state = SignedAnswer.ReadFile(FilePath);
                if (state == null || !SignedAnswer.Time(state["notBeforeUtc"], out var notBefore)) return false;
                return Now < notBefore && notBefore - Now <= TimeSpan.FromDays(1);
            }
        }

        public string KeptKey()
        {
            lock (_gate) return SignedAnswer.Text(SignedAnswer.ReadFile(FilePath)?["key"]);
        }

        /// <summary>True when the kept key should be checked in again (none asked for <paramref name="age"/>).</summary>
        public bool NeedsCheckIn(TimeSpan age)
        {
            lock (_gate)
            {
                var state = SignedAnswer.ReadFile(FilePath);
                if (state == null || SignedAnswer.Text(state["key"]) == null) return false;
                if (!SignedAnswer.Time(state["lastCheckUtc"], out var last)) return true;
                return Now - last >= age || Now < last - ClockSlack;
            }
        }

        /// <summary>What the kept answer allows now.</summary>
        public TrialStatus Evaluate()
        {
            var now = Now;
            lock (_gate)
            {
                var state = SignedAnswer.ReadFile(FilePath);
                var key = SignedAnswer.Text(state?["key"]);
                var s = new TrialStatus { Key = key, Kind = TrialKind.None };
                if (state == null || key == null) { s.Why = "no trial key is kept"; return s; }
                var server = SignedAnswer.Text(state["server"]);
                if (server == "expired" || server == "revoked") { s.Kind = TrialKind.Ended; s.Why = "download.deepcarve.design said the key is " + server; return s; }
                var a = KeptAnswer(state);
                if (a == null) { s.Why = "no good trial answer is kept"; return s; }
                s.Answer = a;
                // the latest time this PC's clock showed (its own stamps), and the website's issued time with its own slack
                var lastSeen = DateTime.MinValue;
                if (SignedAnswer.Time(state["lastSeenUtc"], out var ls) && ls > lastSeen) lastSeen = ls;
                if (SignedAnswer.Time(state["lastCheckUtc"], out var lc) && lc > lastSeen) lastSeen = lc;
                if (now < a.IssuedUtc - IssuedSlack || (lastSeen != DateTime.MinValue && now < lastSeen - ClockSlack))
                { s.Kind = TrialKind.ClockBack; s.Why = "the PC clock was set back"; return s; }
                // this PC's clock was proven ahead: it was more than a day ahead of the website's issued time when the kept
                // answer came in. Then the clock is wrong, not the trial over: a lock only, until a check-in with the clock
                // put right replaces that answer.
                bool provenAhead = SignedAnswer.Time(state["acceptedUtc"], out var acc) && acc > a.IssuedUtc + AheadSlack;
                // the answer is still inside its signed validity: its "not active" can be trusted
                bool inWindow = now < a.ExpiresUtc && now <= a.IssuedUtc.AddDays(a.OfflineDays);
                if (inWindow && !a.Active) { s.Kind = TrialKind.Ended; s.Why = "download.deepcarve.design said the trial is not active"; return s; }
                // owner 2026-12-11 ("No, remove on day 30"): once this PC's clock reaches the signed end of the 30 days the
                // trial is over, online or offline, whether or not the kept answer ran out (files removed once CorelDRAW is
                // closed; a deepcarve.online sign-in brings them back)
                if (now >= a.Ends)
                {
                    if (provenAhead) { s.Kind = TrialKind.ClockAhead; s.Why = "the 30 days look over, but the PC clock was ahead when download.deepcarve.design answered"; return s; }
                    s.Kind = TrialKind.Ended; s.Why = "the 30 days are over"; return s;
                }
                if (!inWindow)
                {
                    // ran out before the 30 days: only a lock
                    if (provenAhead) { s.Kind = TrialKind.ClockAhead; s.Why = "the PC clock was ahead when download.deepcarve.design answered"; return s; }
                    s.Kind = TrialKind.Offline; s.Why = "the trial answer ran out without a check-in"; return s;
                }
                if (lastSeen == DateTime.MinValue || now > lastSeen + TimeSpan.FromMinutes(5))
                {
                    try { state["lastSeenUtc"] = SignedAnswer.Stamp(now); Write(state); }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                s.Kind = TrialKind.Active;
                return s;
            }
        }

        public void Forget()
        {
            lock (_gate) { if (File.Exists(FilePath)) File.Delete(FilePath); }
        }

        private TrialAnswer KeptAnswer(JObject state)
        {
            if (state == null) return null;
            var payload = (state["payload"] as JValue)?.Value as string;
            var signature = (state["signature"] as JValue)?.Value as string;
            var key = SignedAnswer.Text(state["key"]);
            if (payload == null || signature == null || key == null) return null;
            return Verify(payload, signature, key, out _);
        }

        private void Write(JObject o) => SignedAnswer.ReplaceFile(FilePath, o.ToString(Formatting.Indented));

    }
}
