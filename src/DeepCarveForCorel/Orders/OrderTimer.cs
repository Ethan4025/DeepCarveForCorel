using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Artboards;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Proofs;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Orders
{
    /// <summary>
    /// The per-order design time tracker, once per CorelDRAW process.
    ///
    /// The order is the one whose artboard (Documents\DeepCarve\Orders\&lt;order&gt;\&lt;order&gt;.cdr) is the
    /// active CorelDRAW document. Opening the drawing does not start the timer: it starts after the first
    /// two changes to that drawing (shapes made, moved, changed or deleted; events coming in a burst count
    /// as one change, and the first 2 seconds after the drawing comes to the front are ignored so that
    /// automatic work on open is not counted). Coming back to an order already worked on this session
    /// needs one change.
    ///
    /// Time counts only while CorelDRAW is the app in front, the active page is not a plot page ("Plot",
    /// "Plot 2" ...) and no plot work holds it (<see cref="NotTimed"/>). After N minutes (setting, default 5)
    /// with no mouse or keyboard input in CorelDRAW it pauses, and the quiet minutes are not counted; it
    /// starts again on the next change to the drawing. A pause from the docker lasts until Resume.
    ///
    /// Time before the order's first proof (proofs.json, read only, or <see cref="ProofSubmitted"/>) is
    /// First design; after it, Revisions, split by proof round (revision 1 after the first proof, revision 2 after
    /// the second... see <see cref="ProofRevisions"/>; each work period carries its round). Time added by hand (with a note) is Added time; corrections are
    /// negative Added time entries. Kept in time\time.json (<see cref="TimeStore"/>), written every 30 s.
    /// Changes are pushed to the pages as { type: "timer", payload: <see cref="Get"/> }.
    /// </summary>
    public static class OrderTimer
    {
        private const double BurstSeconds = 1.5;         // events closer than this are one change
        private const double OpenGraceSeconds = 2;       // changes right after the drawing comes to the front are ignored
        private const double FlushSeconds = 30;
        private const double PushSeconds = 15;

        private static Application _app;
        private static ArtboardService _boards;
        internal static IDisposable _watch;               // the artboard watch (CorelDRAW's events), never stopped
        private static Dispatcher _ui;
        private static DispatcherTimer _tick;
        private static readonly List<Action<string>> Listeners = new List<Action<string>>();
        private static TimeFile _file = new TimeFile();

        // the active order and its timer
        private static string _order;                     // order of the active artboard (null: none)
        private static bool _running;                     // started (soft conditions may still stop the counting)
        private static bool _manualPause;                 // paused from the docker: only Resume starts it again
        private static bool _idlePaused;                  // paused for no activity: the next change starts it again
        private static int _changes, _needed = 2;         // changes seen / needed before it starts
        private static readonly HashSet<string> Started = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static DateTime _lastChangeAt, _activatedAt, _lastWorkAt, _lastTick, _lastFlush, _lastPush;
        private static int _notTimed;                     // plot work in progress
        private static string _lastState;

        // the current work period
        private static string _sessionId, _sessionOrder, _sessionCat;
        private static int _sessionRev;                   // the proof round the period counts for (0 = first design)
        private static DateTime _sessionStart;
        private static double _sessionSaved;              // seconds of the period already written
        private static double _pendingSec;                // counted and kept, not written yet
        private static double _tentativeSec;              // counted since the last input: dropped if it turns out idle

        private static readonly Dictionary<string, Document> Hooked = new Dictionary<string, Document>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, bool> ProofSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private static DateTime _proofsStamp;

        // ---- starting ------------------------------------------------------------------------------

        /// <summary>Starts the tracker (once; call on the UI thread) and sends its updates to this page too.
        /// The main docker calls it as it starts: Orders.OrderTimer.Start(_corelApp, PostToPage).</summary>
        public static void Start(object corelApp, Action<string> post = null)
        {
            Attach(post);
            var app = corelApp as Application;
            if (_app != null || app == null) return;
            try
            {
                _app = app;
                _ui = Dispatcher.CurrentDispatcher;
                _boards = new ArtboardService(app);
                _file = TimeStore.Load();
                Safe("revisions", MigrateRevisions);
                _lastTick = _lastFlush = _lastPush = DateTime.Now;
                // once per CorelDRAW process: the tracker's own watch is kept for as long as CorelDRAW runs
                _watch = _boards.Watch(id => Safe("switch", () => SwitchTo(id)),
                              a => _ui.BeginInvoke(a, DispatcherPriority.Background));
                app.DocumentClose += d => Safe("close", () => Closed(d));
                AppDomain.CurrentDomain.ProcessExit += (s, e) => Safe("exit", () => { Commit(); Flush(); });
                _tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
                _tick.Tick += (s, e) => Safe("tick", Tick);
                _tick.Start();
                SwitchTo(SafeActiveOrder());
                Log.Write("time: tracker on");
            }
            catch (Exception ex) { Log.Write("time: tracker not on: " + ex.Message); }
        }

        /// <summary>Starts the tracker from a docker request if the docker did not (CorelDRAW taken from
        /// the tools, or from the artboard service), and sends updates to that page.</summary>
        internal static void Ensure(ArtboardService boards, Action<string> post)
        {
            if (_app != null) { Attach(post); return; }
            object app = Tools.ToolKit.App;
            if (app == null && boards != null) app = boards.CorelApp;   // null: no CorelDRAW, the tracker stays off
            Start(app, post);
        }

        /// <summary>Sends "timer" updates to this page as well.</summary>
        public static void Attach(Action<string> post)
        {
            if (post == null) return;
            lock (Listeners) if (!Listeners.Contains(post)) Listeners.Add(post);
        }

        /// <summary>No more "timer" updates to this page (a newer docker took over from it).</summary>
        public static void Detach(Action<string> post)
        {
            if (post == null) return;
            lock (Listeners) Listeners.Remove(post);
        }

        /// <summary>Time is not counted while this is held (plot-file tools). Dispose to release.</summary>
        public static IDisposable NotTimed() { _notTimed++; return new Release(); }
        private sealed class Release : IDisposable
        {
            private bool _done;
            public void Dispose() { if (!_done) { _done = true; _notTimed--; } }
        }

        /// <summary>A proof of the order was just saved: time from now on is Revisions.</summary>
        public static void ProofSubmitted(string orderId)
        {
            if (string.IsNullOrEmpty(orderId)) return;
            Safe("proof", () =>
            {
                ProofSeen[orderId] = true;
                MarkFirstProof(orderId, DateTime.Now);
                Push();
            });
        }

        // ---- the clock -----------------------------------------------------------------------------

        private static void Tick()
        {
            var now = DateTime.Now;
            double delta = Math.Max(0, Math.Min(5, (now - _lastTick).TotalSeconds));   // a sleeping PC is not work
            _lastTick = now;
            var settings = _file.Settings ?? new TimeSettings();

            var active = SafeActiveOrder();
            if (!string.Equals(active, _order, StringComparison.OrdinalIgnoreCase)) SwitchTo(active);
            if (_order != null) HookActive();

            bool front = CorelInFront();
            if (front)
            {
                var lastInput = now.AddMilliseconds(-InputAgeMs());
                if (lastInput > _lastWorkAt) { _lastWorkAt = lastInput; Commit(); }
            }

            bool plot = _notTimed > 0 || OnPlotPage();
            if (_running && !_manualPause && (now - _lastWorkAt).TotalMinutes >= settings.IdleMinutes)
            {
                _tentativeSec = 0;                          // the quiet minutes were not work
                _running = false; _idlePaused = true; _changes = 0; _needed = 1;
                EndSession();
                Log.Write("time: paused, no activity on " + _order);
            }

            bool counting = settings.Enabled && _order != null && _running && !_manualPause && front && !plot;
            if (counting)
            {
                var cat = Category(_order);
                if (_sessionId == null) NewSession();
                else if (cat != _sessionCat || RevisionOf(_order) != _sessionRev) { Commit(); EndSession(); NewSession(); }   // a proof was just made
                _tentativeSec += delta;
            }

            if ((now - _lastFlush).TotalSeconds >= FlushSeconds) Flush();
            var state = StateOf(_order);
            if (state != _lastState || (counting && (now - _lastPush).TotalSeconds >= PushSeconds)) Push();
        }

        /// <summary>A change to an order's drawing.</summary>
        private static void Changed(string order, Shape shape = null)
        {
            var now = DateTime.Now;
            if (!(_file.Settings?.Enabled ?? true)) return;
            if (!string.Equals(order, _order, StringComparison.OrdinalIgnoreCase)) return;   // a background drawing
            if (_notTimed > 0 || OnPlotPage() || OnPlotPage(shape)) return;   // plot work, also shapes put on a plot page
            if ((now - _activatedAt).TotalSeconds < OpenGraceSeconds) return;
            _lastWorkAt = now;
            Commit();
            if (_manualPause || _running) { _lastChangeAt = now; return; }
            if ((now - _lastChangeAt).TotalSeconds > BurstSeconds) _changes++;
            _lastChangeAt = now;
            if (_changes < _needed) return;
            _running = true; _idlePaused = false; _changes = 0;
            Started.Add(order);
            NewSession();
            Log.Write("time: timing " + order);
            Push();
        }

        private static void SwitchTo(string order)
        {
            if (string.Equals(order, _order, StringComparison.OrdinalIgnoreCase) && order != null) return;
            Commit();
            EndSession();
            _order = order;
            _running = false; _idlePaused = false;
            _manualPause = false;                          // a pause covers the work period on the paused order only
            _changes = 0;
            _needed = order != null && Started.Contains(order) ? 1 : 2;
            _activatedAt = DateTime.Now;
            if (order != null) HookActive();
            Push();
        }

        private static void Closed(Document d)
        {
            string key = null;
            try { key = d.FullFileName; } catch { }
            if (!string.IsNullOrEmpty(key)) Hooked.Remove(key);
            Commit();
            Flush();
        }

        // ---- the work period ----------------------------------------------------------------------

        private static void NewSession()
        {
            _sessionId = Guid.NewGuid().ToString("N").Substring(0, 12);
            _sessionOrder = _order;
            _sessionCat = Category(_order);
            _sessionRev = RevisionOf(_order);
            _sessionStart = DateTime.Now;
            _sessionSaved = 0;
            _pendingSec = 0; _tentativeSec = 0;
        }

        private static void EndSession()
        {
            Flush();
            _sessionId = null; _sessionOrder = null; _sessionSaved = 0;
            _pendingSec = 0; _tentativeSec = 0;
        }

        /// <summary>Input or a change came: the time counted since the last one was work.</summary>
        private static void Commit() { _pendingSec += _tentativeSec; _tentativeSec = 0; }

        private static void Flush()
        {
            _lastFlush = DateTime.Now;
            if (_sessionId == null || _pendingSec <= 0) return;
            var order = _sessionOrder; var id = _sessionId; var cat = _sessionCat; var rev = _sessionRev; var sec = _pendingSec;
            var start = _sessionStart.ToString("yyyy-MM-ddTHH:mm:ss"); var end = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
            _pendingSec = 0;
            try
            {
                _file = TimeStore.Update(f =>
                {
                    var o = f.Get(order);
                    if (cat == "revisions") o.RevisionsSec += sec; else o.FirstDesignSec += sec;
                    var s = o.Sessions.FirstOrDefault(x => x.Id == id);
                    if (s == null) { s = new TimeSession { Id = id, Start = start, Category = cat, Revision = rev }; o.Sessions.Add(s); }
                    s.Sec += sec; s.End = end;
                    if (s.Revision == null) s.Revision = rev;
                });
                _sessionSaved += sec;
            }
            catch (Exception ex) { _pendingSec += sec; Log.Write("time: not saved yet: " + ex.Message); }
        }

        // ---- first design or revisions -----------------------------------------------------------

        private static string Category(string order)
        {
            if (order == null) return "first";
            var o = _file.Find(order);
            if (o?.FirstProofAt != null) return "revisions";
            var first = FirstProof(order);
            if (first == null) return "first";
            MarkFirstProof(order, first.Value);
            return "revisions";
        }

        /// <summary>When the order's first proof was saved on this PC (proofs.json, read only), or null.</summary>
        private static DateTime? FirstProof(string order)
        {
            try
            {
                var path = Path.Combine(ProofService.ProofRoot, "proofs.json");
                var stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
                if (stamp != _proofsStamp) { ProofSeen.Clear(); _proofsStamp = stamp; }
                if (ProofSeen.TryGetValue(order, out var seen) && !seen) return null;
                var proofs = new ProofService(null).List(order).Where(p => !p.Sample).ToList();
                ProofSeen[order] = proofs.Count > 0;
                if (proofs.Count == 0) return null;
                var times = proofs.Select(p => DateTime.TryParse(p.CreatedAt, out var t) ? t : DateTime.Now);
                return times.Min();
            }
            catch (Exception ex) { Log.Write("time: proofs not read: " + ex.Message); return null; }
        }

        private static void MarkFirstProof(string order, DateTime at)
        {
            if (_file.Find(order)?.FirstProofAt != null) return;
            try
            {
                _file = TimeStore.Update(f =>
                {
                    var o = f.Get(order);
                    if (o.FirstProofAt == null) o.FirstProofAt = at.ToString("yyyy-MM-ddTHH:mm:ss");
                });
            }
            catch (Exception ex) { Log.Write("time: first proof not saved: " + ex.Message); }
        }

        // ---- proof rounds (revisions) ------------------------------------------------------------

        /// <summary>The proof round work on the order goes to now: 0 = first design, n = after the n-th proof (revision n).</summary>
        private static int RevisionOf(string order)
        {
            if (order == null || Category(order) == "first") return 0;
            int count = 0;
            try { count = ProofRevisions.ProofCount(order); } catch { }
            return Math.Max(1, count);              // a proof seen only from the docker (not in proofs.json yet) is round 1
        }

        /// <summary>
        /// time.json files written before revisions were kept: each work period gets its proof round from the proof
        /// dates (periods before the first proof: 0; after it: the number of proof versions saved by the time it began,
        /// at least 1). Only the new Revision field is filled in: seconds, periods and notes stay exactly as they were.
        /// </summary>
        private static void MigrateRevisions()
        {
            if (!(_file?.Orders?.Values.Any(o => o.Sessions != null && o.Sessions.Any(s => s.Revision == null)) ?? false)) return;
            _file = TimeStore.Update(f =>
            {
                foreach (var kv in f.Orders)
                {
                    var times = ProofRevisions.ProofTimes(kv.Key);
                    foreach (var s in kv.Value.Sessions ?? new List<TimeSession>())
                    {
                        if (s.Revision != null) continue;
                        if (s.Category != "revisions") { s.Revision = 0; continue; }
                        int r = 1;
                        if (DateTime.TryParse(s.Start, out var at)) r = times.Count(t => t <= at);
                        s.Revision = Math.Max(1, Math.Min(r, Math.Max(1, times.Count)));
                    }
                }
                if (f.Version < 2) f.Version = 2;
            });
            Log.Write("time: work periods given their proof round");
        }

        /// <summary>Minutes per proof round: (0, first design), (1, revision 1)... Time typed in by hand is not in here.
        /// Revision time that no period accounts for (should not happen) is listed under round -1.</summary>
        private static List<(int Round, double Min)> Rounds(string order)
        {
            Totals(order, out var first, out var rev, out _, out _);
            var sec = new SortedDictionary<int, double> { [0] = first };
            var o = _file.Find(order);
            double split = 0;
            foreach (var s in o?.Sessions ?? new List<TimeSession>())
            {
                if (s.Category != "revisions") continue;
                int r = Math.Max(1, s.Revision ?? 1);
                sec[r] = (sec.TryGetValue(r, out var v) ? v : 0) + s.Sec;
                split += s.Sec;
            }
            if (_sessionId != null && _sessionCat == "revisions" && string.Equals(order, _sessionOrder, StringComparison.OrdinalIgnoreCase))
            {
                var open = _pendingSec + _tentativeSec;
                int r = Math.Max(1, _sessionRev);
                sec[r] = (sec.TryGetValue(r, out var v) ? v : 0) + open;
                split += open;
            }
            int now = order != null ? RevisionOf(order) : 0;
            for (int r = 1; r <= now; r++) if (!sec.ContainsKey(r)) sec[r] = 0;
            var list = sec.Select(kv => (kv.Key, kv.Value / 60)).ToList();
            if (rev - split > 30) list.Add((-1, (rev - split) / 60));
            return list;
        }

        private static string RoundLabel(int r) => r < 0 ? "Revisions (earlier)" : ProofRevisions.Label(r);

        // ---- what the docker asks -----------------------------------------------------------------

        /// <summary>The time of an order (the active one when orderId is empty), as the page shows it.</summary>
        public static object Get(string orderId)
        {
            var order = string.IsNullOrEmpty(orderId) ? _order : orderId;
            var settings = _file.Settings ?? new TimeSettings();
            var state = StateOf(order);
            if (order == null)
                return new { orderId = (string)null, active = false, running = false, state, stateText = StateText(state, settings),
                             enabled = settings.Enabled, idleMinutes = settings.IdleMinutes };

            Totals(order, out var first, out var rev, out var added, out var current);
            var o = _file.Find(order);
            double fm = Math.Round(first / 60), rm = Math.Round(rev / 60), am = Math.Round(added);
            int proofs = 0;
            try { proofs = ProofRevisions.ProofCount(order); } catch { }
            int revised = Math.Max(0, proofs - 1), manyAt = ProofRevisions.ManyAt;
            var rounds = Rounds(order).Select(r => new { round = r.Round, label = RoundLabel(r.Round), min = Math.Round(r.Min), text = Fmt(r.Min) }).ToList();
            return new
            {
                rounds,                                          // [{ round: 0 (first design) | 1.. (revision n) | -1, label, min, text }]
                proofCount = proofs,                             // proof versions saved on this PC
                revisionCount = revised,                         // revised proofs after the first
                currentRound = order != null ? RevisionOf(order) : 0,
                manyRevisions = revised >= manyAt,
                manyAt,
                orderId = order,
                active = IsActive(order),
                running = state == "running",
                state,
                stateText = StateText(state, settings, order),
                current = Math.Round(current / 60, 1),          // minutes in the current work period
                currentSec = Math.Round(current),
                firstDesignMin = fm,
                revisionsMin = rm,
                addedMin = am,
                totalMin = fm + rm + am,
                firstDesignSec = Math.Round(first),
                revisionsSec = Math.Round(rev),
                hasProof = Category(order) == "revisions",
                firstProofAt = o?.FirstProofAt,
                text = new { firstDesign = Fmt(fm), revisions = Fmt(rm), added = Fmt(am), total = Fmt(fm + rm + am) },
                entries = (o?.Entries ?? new List<TimeEntry>()).OrderByDescending(e => e.At)
                          .Select(e => new { id = e.Id, at = e.At, minutes = e.Minutes, note = e.Note, kind = e.Kind }).ToList(),
                sessions = o?.Sessions?.Count ?? 0,
                sentAt = o?.SentAt,
                enabled = settings.Enabled,
                idleMinutes = settings.IdleMinutes
            };
        }

        /// <summary>Adds time by hand (minutes &gt; 0) or corrects it (minutes &lt; 0); a note is required.</summary>
        public static object Add(string orderId, double minutes, string note)
        {
            if (string.IsNullOrWhiteSpace(orderId)) throw new InvalidOperationException("Open an order first.");
            note = (note ?? "").Trim();
            if (note.Length == 0) throw new InvalidOperationException("Add a note that says what the time was for.");
            if (note.Length > 500) note = note.Substring(0, 500);
            minutes = Math.Round(minutes, 1);
            if (minutes == 0) throw new InvalidOperationException("Enter the minutes to add (or minus minutes to take off).");
            if (Math.Abs(minutes) > 24 * 60) throw new InvalidOperationException("Add at most 24 hours at a time.");
            Totals(orderId, out var first, out var rev, out var added, out _);
            if (first / 60 + rev / 60 + added + minutes < 0)
                throw new InvalidOperationException("That would make the total less than zero.");
            var entry = new TimeEntry
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 12),
                At = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                Minutes = minutes,
                Note = note,
                Kind = minutes < 0 ? "correction" : "added"
            };
            _file = TimeStore.Update(f => f.Get(orderId).Entries.Add(entry));
            Push();
            return Get(orderId);
        }

        /// <summary>Pauses the timer until <see cref="Resume"/>.</summary>
        public static object Pause()
        {
            Commit();
            _manualPause = true;
            EndSession();
            Push();
            return Get(null);
        }

        /// <summary>Starts the timer now on the active order (also after a pause for no activity).</summary>
        public static object Resume()
        {
            _manualPause = false;
            if (_order != null && (_file.Settings?.Enabled ?? true))
            {
                _running = true; _idlePaused = false; _changes = 0;
                _lastWorkAt = DateTime.Now;
                Started.Add(_order);
                if (_sessionId == null) NewSession();
            }
            Push();
            return Get(null);
        }

        public static object GetSettings()
        {
            var s = _file.Settings ?? new TimeSettings();
            return new { enabled = s.Enabled, idleMinutes = s.IdleMinutes };
        }

        public static object SetSettings(bool? enabled, int? idleMinutes)
        {
            _file = TimeStore.Update(f =>
            {
                if (enabled.HasValue) f.Settings.Enabled = enabled.Value;
                if (idleMinutes.HasValue) f.Settings.IdleMinutes = idleMinutes.Value;
            });
            if (!_file.Settings.Enabled)
            {
                Commit(); EndSession();
                _running = false; _idlePaused = false; _changes = 0;
            }
            Push();
            return GetSettings();
        }

        /// <summary>The order note: "Design time: first design 1 h 20 min, revisions 35 min (revision 1 25 min; revision 2
        /// 10 min), added 10 min (15 min customer call; -5 min forgot to pause), total 2 h 05 min. Proofs: 3 (2 revisions)".
        /// Time only: no fee or cost (DeepCarve does the costing).</summary>
        public static string NoteText(string orderId)
        {
            Totals(orderId, out var first, out var rev, out var added, out _);
            double fm = Math.Round(first / 60), rm = Math.Round(rev / 60), am = Math.Round(added);
            var o = _file.Find(orderId);
            var text = "Design time: first design " + Fmt(fm) + ", revisions " + Fmt(rm);
            // each revision on its own: "(revision 1 25 min; revision 2 10 min)"
            List<(int Round, double Min)> rounds;
            try { rounds = Rounds(orderId).Where(r => r.Round != 0).ToList(); } catch { rounds = new List<(int, double)>(); }
            if (rounds.Count > 0 && rm > 0)
                text += " (" + string.Join("; ", rounds.Select(r => RoundLabel(r.Round).ToLowerInvariant() + " " + Fmt(r.Min))) + ")";
            var entries = o?.Entries ?? new List<TimeEntry>();
            if (entries.Count > 0)
                text += ", added " + Fmt(am) + " (" + string.Join("; ",
                    entries.OrderBy(e => e.At).Select(e => Fmt(Math.Round(e.Minutes)) + " " + e.Note)) + ")";
            text += ", total " + Fmt(fm + rm + am);
            int proofs = 0;
            try { proofs = ProofRevisions.ProofCount(orderId); } catch { }
            if (proofs > 0)
                text += ". Proofs: " + proofs + (proofs > 1 ? " (" + (proofs - 1) + (proofs == 2 ? " revision)" : " revisions)") : "");
            return text;
        }

        /// <summary>Sends the time to DeepCarve as a note on the order.</summary>
        public static async Task<object> SendAsync(IDeepCarveClient client, string orderId)
        {
            if (string.IsNullOrWhiteSpace(orderId)) throw new InvalidOperationException("Open an order first.");
            if (string.Equals(orderId, _sessionOrder, StringComparison.OrdinalIgnoreCase)) Flush();
            var text = NoteText(orderId);
            var r = await client.AddOrderNoteAsync(orderId, text);
            string sentAt = null;
            if (r != null && r.Ok)
            {
                sentAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
                try { _file = TimeStore.Update(f => { var o = f.Get(orderId); o.SentAt = sentAt; o.SentText = text; }); }
                catch (Exception ex) { Log.Write("time: sent mark not saved: " + ex.Message); }
            }
            return new { ok = r?.Ok ?? false, message = r?.Message, reason = r?.Reason, text, sentAt };
        }

        // ---- state ----------------------------------------------------------------------------------

        private static string StateOf(string order)
        {
            var s = _file.Settings ?? new TimeSettings();
            if (!s.Enabled) return "off";
            if (order == null) return "none";
            if (!IsActive(order)) return "notActive";
            if (_manualPause) return "paused";
            if (_idlePaused) return "idle";
            if (!_running) return "waiting";
            if (_notTimed > 0 || OnPlotPage()) return "plot";
            if (!CorelInFront()) return "away";
            return "running";
        }

        private static string StateText(string state, TimeSettings s, string order = null)
        {
            switch (state)
            {
                case "off": return "Time tracking is off";
                case "none": return "No order drawing in front";
                case "notActive": return "Not timing: this order's drawing is not in front";
                case "paused": return string.IsNullOrEmpty(order) ? "Paused" : "Paused on order " + order + ". Press Resume to start again.";
                case "idle": return "Paused after " + s.IdleMinutes + " min with no activity. Starts again when you change the drawing.";
                case "waiting": return "Starts when you start working on the drawing";
                case "plot": return "Not timed: plot work";
                case "away": return "Paused while CorelDRAW is not in front";
                default: return "Timing";
            }
        }

        private static bool IsActive(string order) => order != null && string.Equals(order, _order, StringComparison.OrdinalIgnoreCase);

        /// <summary>Stored seconds plus what is counted but not written yet; added time in minutes.</summary>
        private static void Totals(string order, out double firstSec, out double revSec, out double addedMin, out double currentSec)
        {
            var o = _file.Find(order);
            firstSec = o?.FirstDesignSec ?? 0;
            revSec = o?.RevisionsSec ?? 0;
            addedMin = o?.AddedMin ?? 0;
            currentSec = 0;
            if (_sessionId != null && string.Equals(order, _sessionOrder, StringComparison.OrdinalIgnoreCase))
            {
                var open = _pendingSec + _tentativeSec;
                if (_sessionCat == "revisions") revSec += open; else firstSec += open;
                currentSec = _sessionSaved + open;
            }
        }

        /// <summary>"35 min", "1 h 20 min", "2 h 05 min", "-5 min".</summary>
        public static string Fmt(double minutes)
        {
            var m = (long)Math.Round(minutes);
            var sign = m < 0 ? "-" : "";
            m = Math.Abs(m);
            return m < 60 ? sign + m + " min" : sign + (m / 60) + " h " + (m % 60).ToString("00") + " min";
        }

        private static void Push()
        {
            _lastPush = DateTime.Now;
            _lastState = StateOf(_order);
            Action<string>[] to;
            lock (Listeners) to = Listeners.ToArray();
            if (to.Length == 0) return;
            string json;
            try { json = JsonConvert.SerializeObject(new { type = "timer", payload = Get(null) }); }
            catch (Exception ex) { Log.Write("time: update not made: " + ex.Message); return; }
            foreach (var p in to)
            {
                try { p(json); } catch (Exception ex) { Log.Write("time: update not sent: " + ex.Message); }
            }
        }

        // ---- CorelDRAW --------------------------------------------------------------------------------

        private static string SafeActiveOrder()
        {
            try { return _boards?.ActiveOrderId(); } catch { return null; }
        }

        /// <summary>Listens to the changes of the active order's drawing (once per drawing).</summary>
        private static void HookActive()
        {
            Document doc = null; string key = null;
            try { doc = _app?.ActiveDocument; key = doc?.FullFileName; } catch { }
            if (doc == null || string.IsNullOrEmpty(key) || Hooked.ContainsKey(key)) return;
            var order = _order;
            try
            {
                doc.ShapeCreate += s => Safe("change", () => Changed(order, s));
                doc.ShapeChange += (s, scope) => Safe("change", () => Changed(order, s));
                doc.ShapeMove += s => Safe("change", () => Changed(order, s));
                doc.ShapeTransform += s => Safe("change", () => Changed(order, s));
                doc.ShapeDistort += s => Safe("change", () => Changed(order, s));
                doc.ShapeDelete += n => Safe("change", () => Changed(order));
                Hooked[key] = doc;                        // keeps the drawing's event link alive
            }
            catch (Exception ex) { Hooked[key] = doc; Log.Write("time: drawing changes not followed: " + ex.Message); }
        }

        /// <summary>True when the shape sits on a page named Plot / Plot N (e.g. copied there by Make a plot page).</summary>
        private static bool OnPlotPage(Shape s)
        {
            if (s == null) return false;
            try
            {
                var name = (s.Page?.Name ?? "").Trim();
                return name.Equals("Plot", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("Plot ", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static bool OnPlotPage()
        {
            try
            {
                var name = (_app?.ActiveDocument?.ActivePage?.Name ?? "").Trim();
                return name.Equals("Plot", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("Plot ", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        private static readonly uint OwnPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        /// <summary>Milliseconds since the last mouse or keyboard input (any app; used only while CorelDRAW is in front).</summary>
        private static double InputAgeMs()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref info)) return 0;
            return unchecked((uint)Environment.TickCount - info.dwTime);
        }

        private static bool CorelInFront()
        {
            try
            {
                var h = GetForegroundWindow();
                if (h == IntPtr.Zero) return false;
                GetWindowThreadProcessId(h, out var pid);
                return pid == OwnPid;
            }
            catch { return false; }
        }

        private static void Safe(string what, Action a)
        {
            try { a(); } catch (Exception ex) { Log.Write("time: " + what + " failed: " + ex.Message); }
        }
    }
}
