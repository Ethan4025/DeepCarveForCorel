using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Orders
{
    /// <summary>The time tracker's file: %LOCALAPPDATA%\DeepCarveForCorel\time\time.json.</summary>
    public sealed class TimeFile
    {
        /// <summary>1: as first written; 2: every work period carries its proof round (Revision).</summary>
        public int Version { get; set; } = 1;
        public TimeSettings Settings { get; set; } = new TimeSettings();
        /// <summary>Order ID -> the time kept for it.</summary>
        public Dictionary<string, OrderTime> Orders { get; set; } = new Dictionary<string, OrderTime>(StringComparer.OrdinalIgnoreCase);

        public OrderTime Get(string orderId)
        {
            if (!Orders.TryGetValue(orderId, out var o)) { o = new OrderTime(); Orders[orderId] = o; }
            return o;
        }

        public OrderTime Find(string orderId)
            => orderId != null && Orders.TryGetValue(orderId, out var o) ? o : null;
    }

    /// <summary>The time tracker's settings (shown on the one DeepCarve settings page).</summary>
    public sealed class TimeSettings
    {
        /// <summary>Time tracking on or off.</summary>
        public bool Enabled { get; set; } = true;
        /// <summary>Minutes without mouse or keyboard in CorelDRAW before the timer pauses.</summary>
        public int IdleMinutes { get; set; } = 5;

        public TimeSettings Normalized()
        {
            if (IdleMinutes < 1) IdleMinutes = 1;
            if (IdleMinutes > 60) IdleMinutes = 60;
            return this;
        }
    }

    /// <summary>The design time of one order.</summary>
    public sealed class OrderTime
    {
        /// <summary>Timed seconds before the order's first proof was saved.</summary>
        public double FirstDesignSec { get; set; }
        /// <summary>Timed seconds after the first proof.</summary>
        public double RevisionsSec { get; set; }
        /// <summary>When the first proof was seen (ISO 8601, local); null while there is none.</summary>
        public string FirstProofAt { get; set; }
        /// <summary>Timed work periods.</summary>
        public List<TimeSession> Sessions { get; set; } = new List<TimeSession>();
        /// <summary>Time added or corrected by hand (Added time).</summary>
        public List<TimeEntry> Entries { get; set; } = new List<TimeEntry>();
        /// <summary>When the time was last sent to DeepCarve as an order note, and the text sent.</summary>
        public string SentAt { get; set; }
        public string SentText { get; set; }

        [JsonIgnore] public double AddedMin => Entries?.Sum(e => e.Minutes) ?? 0;
    }

    /// <summary>One timed work period. A period never spans the first proof: the category changes there.</summary>
    public sealed class TimeSession
    {
        public string Id { get; set; }
        public string Start { get; set; }              // ISO 8601, local
        public string End { get; set; }
        public double Sec { get; set; }
        public string Category { get; set; }           // first | revisions
        /// <summary>Which proof round the time went to: 0 = first design, 1 = revision 1 (after the first proof)... Missing in
        /// files written before 2026-12-04: filled in once from the proof dates (OrderTimer), never changing the seconds.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public int? Revision { get; set; }
    }

    /// <summary>Time added by hand: positive (added) or negative (correction), always with a note.</summary>
    public sealed class TimeEntry
    {
        public string Id { get; set; }
        public string At { get; set; }                 // ISO 8601, local
        public double Minutes { get; set; }
        public string Note { get; set; }
        public string Kind { get; set; }               // added | correction
    }

    /// <summary>
    /// Reads and writes time.json: one writer at a time across CorelDRAW windows (named mutex), every
    /// change read-modify-written through a temp file (File.Replace keeps time.json.bak). A damaged file
    /// is kept beside it (time.json.damaged-...) and never silently overwritten.
    /// </summary>
    public static class TimeStore
    {
        private const string MutexName = "DeepCarveForCorel.TimeStore";

        public static string Folder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "time");
        public static string FilePath => Path.Combine(Folder, "time.json");

        /// <summary>The file as it is now (an empty one when it does not exist or cannot be read).</summary>
        public static TimeFile Load()
        {
            try { return WithGate(() => Read(keepDamaged: false)); }
            catch (Exception ex) { Log.Write("time: store unreadable: " + ex.Message); return new TimeFile(); }
        }

        /// <summary>Applies a change to the file as it is on disk now and returns the saved result.</summary>
        public static TimeFile Update(Action<TimeFile> change)
        {
            return WithGate(() =>
            {
                var f = Read(keepDamaged: true);
                change(f);
                f.Settings = (f.Settings ?? new TimeSettings()).Normalized();
                Directory.CreateDirectory(Folder);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(f, Formatting.Indented));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak");
                else File.Move(tmp, FilePath);
                return f;
            });
        }

        private static TimeFile Read(bool keepDamaged)
        {
            if (!File.Exists(FilePath)) return new TimeFile();
            try
            {
                var f = JsonConvert.DeserializeObject<TimeFile>(File.ReadAllText(FilePath)) ?? new TimeFile();
                f.Settings = (f.Settings ?? new TimeSettings()).Normalized();
                // the dictionary read from JSON compares case-sensitively: give it the right comparer
                f.Orders = new Dictionary<string, OrderTime>(f.Orders ?? new Dictionary<string, OrderTime>(), StringComparer.OrdinalIgnoreCase);
                foreach (var o in f.Orders.Values)
                {
                    if (o.Sessions == null) o.Sessions = new List<TimeSession>();
                    if (o.Entries == null) o.Entries = new List<TimeEntry>();
                }
                return f;
            }
            catch (JsonException ex)
            {
                if (!keepDamaged) throw;
                var keep = FilePath + ".damaged-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                File.Copy(FilePath, keep, true);
                Log.Write("time: store damaged, kept as " + keep + ": " + ex.Message);
                return new TimeFile();
            }
        }

        private static T WithGate<T>(Func<T> work)
        {
            using (var gate = new Mutex(false, MutexName))
            {
                bool held = false;
                try
                {
                    try { held = gate.WaitOne(TimeSpan.FromSeconds(5)); }
                    catch (AbandonedMutexException) { held = true; }
                    if (!held) throw new InvalidOperationException("The design time list is in use by another CorelDRAW window. Try again.");
                    return work();
                }
                finally { if (held) gate.ReleaseMutex(); }
            }
        }
    }
}
