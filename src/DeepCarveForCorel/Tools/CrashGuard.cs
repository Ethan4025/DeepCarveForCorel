using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The add-on's crash safety net (owner, 2026-12-09, 0.1.5: "after I added a base and then a polish margin on the base it
    /// crashed"; CorelDRAW vanished with no event, no dump and nothing in the log after the last line).
    /// <list type="bullet">
    /// <item>Installed once at the add-on's start (<see cref="Start"/>, from ToolKit.Use): an error nobody caught is logged
    /// with its stack (AppDomain.UnhandledException: logged, cannot be stopped; a lost task's error: logged and marked seen).
    /// On CorelDRAW's thread (Dispatcher.UnhandledException, every dispatcher DeepCarve uses) an error that comes from
    /// DeepCarve's code is logged, marked handled (CorelDRAW keeps running, only that action stops) and a small note is shown
    /// over the docker at most once a minute (<see cref="NoteText"/>). An error that is not DeepCarve's is only logged and
    /// left to CorelDRAW as before.</item>
    /// <item>Every WebView2 of the add-on is watched (<see cref="WatchWeb"/>): a failed browser process is logged with its
    /// kind and reason, and a page whose render process ended is loaded again (at most 3 times in 5 minutes).</item>
    /// <item>A trail of the page actions (<see cref="Begin"/>): one short log line per action (the same one at most once
    /// in 10 s; the page's own log lines and file chunks are not actions at all), and the action running now (the newest one
    /// still running; else the last one, done) with its state and time kept in
    /// %LOCALAPPDATA%\DeepCarveForCorel\last-action-&lt;pid&gt;.txt. A file running-&lt;pid&gt;.txt says this CorelDRAW is
    /// running (one per CorelDRAW, review 2026-12-09: two at once never overwrite each other's); both are deleted when
    /// CorelDRAW quits (Quit, process exit, unload). One left at a start, by a CorelDRAW that is gone, means it closed
    /// unexpectedly: "CorelDRAW closed unexpectedly ...; last DeepCarve action: X at T" is logged.</item>
    /// <item>Error lines are limited (<see cref="ErrorLogLevel"/>): the same error (type and first frame) with its stack the
    /// first 3 times, at most 5 lines a minute, then one count line, so an error that keeps coming back cannot fill the disk.</item>
    /// </list>
    /// The rules are pure (<see cref="TrailLine"/>, <see cref="ParseTrail"/>, <see cref="RunningLine"/>,
    /// <see cref="ParseRunning"/>, <see cref="UncleanReport"/>, <see cref="IsOurs"/>, <see cref="NoteDue"/>,
    /// <see cref="LogDue"/>, <see cref="ErrorLogLevel"/>, <see cref="ReloadFor"/>, <see cref="ReloadAllowed"/>), checked by CrashGuardSelfTest; the
    /// folder is <see cref="Folder"/> (a temp folder in the test). Nothing here ever throws.
    /// </summary>
    internal static class CrashGuard
    {
        /// <summary>This CorelDRAW's trail file (one per process: two CorelDRAWs at once keep their own).</summary>
        public static string TrailFileOf(int pid) => "last-action-" + pid.ToString(CultureInfo.InvariantCulture) + ".txt";
        /// <summary>This CorelDRAW's running flag (one per process).</summary>
        public static string RunningFileOf(int pid) => "running-" + pid.ToString(CultureInfo.InvariantCulture) + ".txt";
        private const string RunningPattern = "running-*.txt";
        public const string NoteText = "DeepCarve hit a problem and stopped that action (details in the log).";

        /// <summary>The trail's folder (%LOCALAPPDATA%\DeepCarveForCorel; a temp folder in the self-test).</summary>
        internal static string Folder = DefaultFolder();

        private static string DefaultFolder()
        {
            try { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel"); }
            catch { return null; }
        }

        private static string PathOf(string name) => string.IsNullOrEmpty(Folder) ? null : Path.Combine(Folder, name);

        // ------------------------------------------------------------------ start

        private static bool _started;
        private static int _pid = -1;
        /// <summary>This CorelDRAW's process id (0 when unknown).</summary>
        internal static int MyPid
        {
            get
            {
                if (_pid < 0) { try { using (var p = Process.GetCurrentProcess()) _pid = p.Id; } catch { _pid = 0; } }
                return _pid;
            }
        }

        /// <summary>Once per CorelDRAW: the handlers, the last session's check and the running flag. Never throws.</summary>
        public static void Start(global::Corel.Interop.VGCore.Application app)
        {
            if (_started) return;
            _started = true;
            try
            {
                var domain = AppDomain.CurrentDomain;
                domain.UnhandledException += OnDomainError;
                TaskScheduler.UnobservedTaskException += OnLostTask;
                domain.ProcessExit += (s, e) => ClosedCleanly();
                domain.DomainUnload += (s, e) => ClosedCleanly();
            }
            catch (Exception ex) { Log.Write("safety: error handlers not installed: " + ex.Message); }
            try { WatchDispatcher(Dispatcher.CurrentDispatcher); } catch { }
            // (Quit is also a method of Application: the event is taken from its events interface)
            try { if (app != null) ((global::Corel.Interop.VGCore.DIVGApplicationEvents_Event)app).Quit += ClosedCleanly; }
            catch (Exception ex) { Log.Write("safety: CorelDRAW's Quit not heard: " + ex.Message); }
            CheckLastSession();
        }

        // every running flag left by a CorelDRAW that is gone (its trail with it), then this session's flag
        private static void CheckLastSession()
        {
            try
            {
                if (!string.IsNullOrEmpty(Folder) && Directory.Exists(Folder))
                    foreach (var f in Directory.GetFiles(Folder, RunningPattern))
                    {
                        var r = ParseRunning(ReadPath(f));
                        if (r != null && (r.Value.Pid == MyPid || Alive(r.Value.Pid))) continue;   // this one, or one still running
                        if (r != null)
                        {
                            var report = UncleanReport(ReadPath(f), Read(TrailFileOf(r.Value.Pid)), MyPid, Alive);
                            if (report != null) Log.Write(report);
                            try { var t = PathOf(TrailFileOf(r.Value.Pid)); if (t != null && File.Exists(t)) File.Delete(t); } catch { }
                        }
                        try { File.Delete(f); } catch { }
                    }
                Write(RunningFileOf(MyPid), RunningLine(MyPid, DateTime.UtcNow));
            }
            catch (Exception ex) { Log.Write("safety: last session not checked: " + ex.Message); }
        }

        private static bool _closed;

        /// <summary>CorelDRAW is quitting: this process's running flag and trail go.</summary>
        private static void ClosedCleanly()
        {
            if (_closed) return;
            _closed = true;
            foreach (var name in new[] { RunningFileOf(MyPid), TrailFileOf(MyPid) })
                try { var f = PathOf(name); if (f != null && File.Exists(f)) File.Delete(f); } catch { }
        }

        /// <summary>A CorelDRAW still running with that process id (then its flag or 3D marker is no crash).</summary>
        internal static bool Alive(int pid)
        {
            try
            {
                if (pid <= 0) return false;
                using (var p = Process.GetProcessById(pid))
                    return !p.HasExited && p.ProcessName.IndexOf("CorelDRW", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ the handlers

        private static readonly HashSet<Dispatcher> _dispatchers = new HashSet<Dispatcher>();

        /// <summary>Hears the errors nobody caught on this dispatcher's thread (once per dispatcher).</summary>
        public static void WatchDispatcher(Dispatcher d)
        {
            if (d == null) return;
            try
            {
                lock (_dispatchers) { if (!_dispatchers.Add(d)) return; }
                d.UnhandledException += OnDispatcherError;
            }
            catch (Exception ex) { Log.Write("safety: dispatcher not watched: " + ex.Message); }
        }

        private static void OnDispatcherError(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                var ex = e.Exception;
                if (IsOurs(ex))
                {
                    LogError("safety: DeepCarve error on CorelDRAW's thread (that action stopped, CorelDRAW kept running): ", ex);
                    e.Handled = true;
                    // CorelDRAW's events and screen back on, as after any failed DeepCarve action (it may have stopped half
                    // way). Review 2026-12-09: never while a DeepCarve action, tool, face link or export is still running
                    // (this error may come in a message loop it let run, e.g. Update's question): it turns them back on itself
                    // when it ends, and turning them on in the middle would send every shape it makes to the other dockers
                    try { if (RedrawNow(OpenActions, ToolKit.Running, ShapeBuilder.SbLinks.Busy, Proof3D.Proof3DArt.Exporting)) ToolKit.Redraw(); } catch { }
                    Note(null);
                }
                else LogError("safety: an error on CorelDRAW's thread that is not DeepCarve's (left to CorelDRAW): ", ex, shortOnly: true);
            }
            catch { }
        }

        private static void OnDomainError(object sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                Log.Write("safety: an error nobody caught" + (e.IsTerminating ? " (CorelDRAW is closing because of it)" : "")
                    + (IsOurs(e.ExceptionObject as Exception) ? ", from DeepCarve" : "") + ": " + e.ExceptionObject);
                WriteTrailState("crashed");
            }
            catch { }
        }

        private static void OnLostTask(object sender, UnobservedTaskExceptionEventArgs e)
        {
            try
            {
                e.SetObserved();
                if (IsOurs(e.Exception)) LogError("safety: a background task's error nobody looked at: ", e.Exception);
            }
            catch { }
        }

        /// <summary>An error caught at one of the add-on's entries (a page message, a docker's start): logged with its
        /// stack, and the note shown over <paramref name="at"/> (or the newest docker on screen).</summary>
        public static void Caught(string where, Exception ex, FrameworkElement at = null)
        {
            try
            {
                LogError("safety: " + where + " failed (stopped there, CorelDRAW kept running): ", ex);
                Note(at);
            }
            catch { }
        }

        /// <summary>Runs a handler's body; an error is <see cref="Caught"/>. For event handlers and timers.</summary>
        public static void Safe(string where, Action work, FrameworkElement at = null)
        {
            try { work(); }
            catch (Exception ex) { Caught(where, ex, at); }
        }

        /// <summary>Whether an error comes from DeepCarve's code (its text names a DeepCarve class). Pure.</summary>
        internal static bool IsOurs(Exception ex)
        {
            if (ex == null) return false;
            string text;
            try { text = ex.ToString(); } catch { return false; }
            return text.IndexOf("DeepCarve.", StringComparison.Ordinal) >= 0;
        }

        /// <summary>Whether the safety net turns CorelDRAW's events and screen back on now (pure): only when nothing of
        /// DeepCarve is still running (no page action open, no tool, no face link, no 3D export).</summary>
        internal static bool RedrawNow(int openActions, bool toolRunning, bool linksBusy, bool exporting)
            => openActions <= 0 && !toolRunning && !linksBusy && !exporting;

        // ------------------------------------------------------------------ error lines, limited

        /// <summary>How often one error (its type and first frame) was logged in its current minute.</summary>
        internal sealed class ErrorSeen { public int WindowStart, InWindow, Total, Skipped; }

        public const int ErrorsWithStack = 3, ErrorsPerMinute = 5;

        /// <summary>
        /// Whether an error is logged now (pure; review 2026-12-09: an error that keeps coming back every timer tick used to
        /// close CorelDRAW, now it is stopped and would come back for ever): 2 with its stack (the first
        /// <see cref="ErrorsWithStack"/> times), 1 its first line only, 0 not at all (more than <see cref="ErrorsPerMinute"/>
        /// in a minute). <paramref name="skipped"/>: the lines not written in the minute before, said once a new minute starts.
        /// </summary>
        internal static int ErrorLogLevel(ErrorSeen seen, int nowTick, out int skipped)
        {
            skipped = 0;
            int since = unchecked(nowTick - seen.WindowStart);
            if (seen.InWindow == 0 || since < 0 || since >= 60000)
            {
                skipped = seen.Skipped;
                seen.Skipped = 0; seen.InWindow = 0; seen.WindowStart = nowTick;
            }
            seen.InWindow++; seen.Total++;
            if (seen.InWindow > ErrorsPerMinute) { seen.Skipped++; return 0; }
            return seen.Total <= ErrorsWithStack ? 2 : 1;
        }

        /// <summary>The same error, for <see cref="ErrorLogLevel"/> (pure): its type and the first frame of its stack.</summary>
        internal static string ErrorKey(Exception ex)
        {
            if (ex == null) return "?";
            var inner = ex;
            while (inner.InnerException != null && (inner is AggregateException || inner is System.Reflection.TargetInvocationException)) inner = inner.InnerException;
            string frame = "";
            try
            {
                var st = inner.StackTrace ?? "";
                int nl = st.IndexOf('\n');
                frame = (nl >= 0 ? st.Substring(0, nl) : st).Trim();
            }
            catch { }
            return inner.GetType().FullName + "@" + frame;
        }

        private static readonly Dictionary<string, ErrorSeen> _errors = new Dictionary<string, ErrorSeen>(StringComparer.Ordinal);
        /// <summary>Where the error lines go (the add-on's log; a list in the self-test).</summary>
        internal static Action<string> ErrorLogTo = s => Log.Write(s);

        // one error line, limited per error (ErrorLogLevel); never throws
        internal static void LogError(string head, Exception ex, bool shortOnly = false)
        {
            try
            {
                int level, skipped;
                lock (_errors)
                {
                    var key = ErrorKey(ex);
                    if (!_errors.TryGetValue(key, out var seen))
                    {
                        if (_errors.Count > 200) _errors.Clear();
                        _errors[key] = seen = new ErrorSeen();
                    }
                    level = ErrorLogLevel(seen, Environment.TickCount, out skipped);
                }
                if (skipped > 0) ErrorLogTo("safety: the same error came " + skipped + " more time(s) in the minute before (not logged): " + Short(ex));
                if (level == 0) return;
                ErrorLogTo(head + (level == 2 && !shortOnly ? (ex?.ToString() ?? "?") : Short(ex) + (level == 1 ? " (again; stack logged before)" : "")));
            }
            catch { }
        }

        private static string Short(Exception ex)
        {
            if (ex == null) return "?";
            var m = ex.Message ?? "";
            return ex.GetType().Name + ": " + (m.Length > 200 ? m.Substring(0, 200) : m);
        }

        // ------------------------------------------------------------------ the note over a docker

        private static readonly List<WeakReference<FrameworkElement>> _dockers = new List<WeakReference<FrameworkElement>>();
        private static bool _noted;
        private static int _notedAt;

        /// <summary>A docker the note may be shown over; its dispatcher is watched too.</summary>
        public static void Watch(FrameworkElement docker)
        {
            if (docker == null) return;
            try
            {
                WatchDispatcher(docker.Dispatcher);
                lock (_dockers)
                {
                    _dockers.RemoveAll(w => !w.TryGetTarget(out _));
                    _dockers.Add(new WeakReference<FrameworkElement>(docker));
                }
            }
            catch { }
        }

        /// <summary>Whether the note may be shown again (pure): the first time, then once a minute.</summary>
        internal static bool NoteDue(bool notedBefore, int lastTick, int nowTick)
        {
            if (!notedBefore) return true;
            int since = unchecked(nowTick - lastTick);
            return since < 0 || since >= 60000;
        }

        private static void Note(FrameworkElement at)
        {
            try
            {
                int now = Environment.TickCount;
                if (!NoteDue(_noted, _notedAt, now)) return;
                var target = OnScreen(at) ? at : null;
                if (target == null)
                    lock (_dockers)
                        for (int i = _dockers.Count - 1; i >= 0 && target == null; i--)
                            if (_dockers[i].TryGetTarget(out var d) && d.Dispatcher.CheckAccess() && OnScreen(d)) target = d;
                if (target == null) return;   // nothing on screen: only the log (the next error may show it)
                _noted = true; _notedAt = now;
                target.Dispatcher.BeginInvoke(new Action(() => ShowNote(target)), DispatcherPriority.Background);
            }
            catch { }
        }

        private static bool OnScreen(FrameworkElement d)
        {
            try { return d != null && d.Dispatcher.CheckAccess() && d.IsLoaded && d.IsVisible && d.ActualWidth > 60 && d.ActualHeight > 40; }
            catch { return false; }
        }

        // a small yellow note over the docker's top (a Popup: it shows over the page's browser), gone after 8 s or a click
        private static void ShowNote(FrameworkElement target)
        {
            try
            {
                if (!OnScreen(target)) return;
                var text = new TextBlock
                {
                    Text = NoteText, TextWrapping = TextWrapping.Wrap, FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x3d, 0x2e, 0x05))
                };
                var box = new Border
                {
                    Child = text, Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1),
                    Background = new SolidColorBrush(Color.FromRgb(0xff, 0xf4, 0xcc)), BorderBrush = new SolidColorBrush(Color.FromRgb(0xe0, 0xb8, 0x4c)),
                    MaxWidth = Math.Max(160, target.ActualWidth - 16), Cursor = System.Windows.Input.Cursors.Hand
                };
                var pop = new Popup
                {
                    Child = box, PlacementTarget = target, Placement = PlacementMode.Relative, HorizontalOffset = 8, VerticalOffset = 8,
                    StaysOpen = true, Focusable = false
                };
                var timer = new DispatcherTimer(DispatcherPriority.Background, target.Dispatcher) { Interval = TimeSpan.FromSeconds(8) };
                RoutedEventHandler unloaded = null;
                void Close()
                {
                    try { timer.Stop(); pop.IsOpen = false; } catch { }
                    try { if (unloaded != null) target.Unloaded -= unloaded; unloaded = null; } catch { }   // no handler left behind
                }
                unloaded = (s, e) => Close();
                timer.Tick += (s, e) => Close();
                box.MouseDown += (s, e) => Close();
                target.Unloaded += unloaded;
                pop.IsOpen = true;
                timer.Start();
            }
            catch (Exception ex) { Log.Write("safety: the note was not shown: " + ex.Message); }
        }

        // ------------------------------------------------------------------ the pages' browsers

        /// <summary>Logs a failed browser process of this page (kind, reason, exit code); a page whose render process ended
        /// is loaded again (at most 3 times in 5 minutes).</summary>
        public static void WatchWeb(CoreWebView2 core, string who)
        {
            if (core == null) return;
            try
            {
                var reloads = new List<int>();
                core.ProcessFailed += (s, e) =>
                {
                    try
                    {
                        string kind = "?", reason = "?"; int code = 0;
                        try { kind = e.ProcessFailedKind.ToString(); } catch { }
                        try { reason = e.Reason.ToString(); } catch { }
                        try { code = e.ExitCode; } catch { }
                        Log.Write("safety: " + who + ": the page's browser process failed (" + kind + ", " + reason + ", exit code " + code + ")");
                        int now = Environment.TickCount;
                        if (!ReloadFor(kind)) return;
                        if (!ReloadAllowed(reloads, now)) { Log.Write("safety: " + who + ": not loaded again (3 times in 5 minutes already); close and open it"); return; }
                        reloads.Add(now);
                        Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() =>
                        {
                            try { core.Reload(); Log.Write("safety: " + who + ": the page was loaded again"); }
                            catch (Exception ex) { Log.Write("safety: " + who + ": the page was not loaded again: " + ex.Message); }
                        }), DispatcherPriority.Background);
                    }
                    catch { }
                };
            }
            catch (Exception ex) { Log.Write("safety: " + who + ": the browser is not watched: " + ex.Message); }
        }

        /// <summary>Whether a failed process kind loads the page again (pure): only the page's own render process ended.</summary>
        internal static bool ReloadFor(string kind) => kind == "RenderProcessExited";

        /// <summary>Whether another reload is allowed (pure): fewer than 3 in the last 5 minutes.</summary>
        internal static bool ReloadAllowed(IList<int> ticks, int nowTick)
        {
            int n = 0;
            foreach (var t in ticks ?? new List<int>())
            {
                int since = unchecked(nowTick - t);
                if (since >= 0 && since < 5 * 60 * 1000) n++;
            }
            return n < 3;
        }

        // ------------------------------------------------------------------ the trail of the last action

        private static int _seq, _shown;
        /// <summary>Where the action lines go (the add-on's log; a list in the self-test, which never writes the real log).</summary>
        internal static Action<string> LogTo = s => Log.Write(s);
        private static readonly Dictionary<string, int> _loggedAt = new Dictionary<string, int>(StringComparer.Ordinal);
        private static string _lastTrail;
        // the actions still running, oldest first (review 2026-12-09: an inner or refused action that ends puts the one
        // still running back in the trail, so a crash in the rest of an Update is never reported as the inner one)
        private static readonly List<Trail> _open = new List<Trail>();

        /// <summary>Page actions still running now (begun, not disposed).</summary>
        internal static int OpenActions { get { lock (_open) return _open.Count; } }

        /// <summary>
        /// A page action starts (<paramref name="where"/>: "shape builder", "3d proof", "orders", "window"...): one log line
        /// (<see cref="LogDue"/>) and the trail file "where|action|running|utc"; disposing it writes the newest action still
        /// running back, or "done" when none is left. Null when nothing was written: no action, or the page's own log lines
        /// and file chunks (review 2026-12-09: they are no actions, never in the trail). Never throws.
        /// </summary>
        public static IDisposable Begin(string where, string action)
        {
            try
            {
                var w = Word(where); var a = Word(action);
                if (a.Length == 0 || Chatty.Contains(a)) return null;
                int now = Environment.TickCount;
                lock (_loggedAt)
                {
                    _loggedAt.TryGetValue(w + " " + a, out var last);
                    if (LogDue(a, _loggedAt.ContainsKey(w + " " + a), last, now)) { _loggedAt[w + " " + a] = now; LogTo("action: " + w + " " + a); }
                }
                var t = new Trail { Where = w, Action = a, Utc = DateTime.UtcNow };
                lock (_open)
                {
                    t.Seq = ++_seq;
                    _open.Add(t);
                    _shown = t.Seq;
                    WriteTrail(TrailLine(w, a, "running", t.Utc));
                }
                return t;
            }
            catch { return null; }
        }

        private sealed class Trail : IDisposable
        {
            public string Where, Action; public int Seq; public DateTime Utc; private bool _done;
            public void Dispose()
            {
                if (_done) return;
                _done = true;
                try
                {
                    lock (_open)
                    {
                        _open.Remove(this);
                        var still = _open.Count > 0 ? _open[_open.Count - 1] : null;
                        if (still == null) { _shown = Seq; WriteTrail(TrailLine(Where, Action, "done", DateTime.UtcNow)); }
                        else if (_shown != still.Seq) { _shown = still.Seq; WriteTrail(TrailLine(still.Where, still.Action, "running", still.Utc)); }
                    }
                }
                catch { }
            }
        }

        // the last action marked crashed (the process is going: an error nobody caught)
        private static void WriteTrailState(string state)
        {
            var t = ParseTrail(_lastTrail);
            if (t != null) WriteTrail(TrailLine(t.Where, t.Action, state, t.Utc));
        }

        private static void WriteTrail(string line)
        {
            _lastTrail = line;
            Write(TrailFileOf(MyPid), line);
        }

        /// <summary>The page's own log lines and file chunks: never logged as actions (they come by the hundred).</summary>
        private static readonly HashSet<string> Chatty = new HashSet<string>(StringComparer.Ordinal) { "log", "chunk" };

        /// <summary>Whether an action's log line is written now (pure): never for a chatty one, else not again within 10 s
        /// of the same one.</summary>
        internal static bool LogDue(string action, bool loggedBefore, int lastTick, int nowTick)
        {
            if (Chatty.Contains(action ?? "")) return false;
            if (!loggedBefore) return true;
            int since = unchecked(nowTick - lastTick);
            return since < 0 || since >= 10000;
        }

        /// <summary>An action or place name made safe for a line (pure): letters, digits and . _ - and spaces, at most 40.</summary>
        internal static string Word(string s)
        {
            var w = new string((s ?? "").Where(c => char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-' || c == ' ').ToArray()).Trim();
            return w.Length > 40 ? w.Substring(0, 40) : w;
        }

        /// <summary>One trail line (pure).</summary>
        internal sealed class TrailSeen { public string Where, Action, State; public DateTime Utc; }

        /// <summary>"where|action|state|utc" (pure).</summary>
        internal static string TrailLine(string where, string action, string state, DateTime utc)
            => Word(where) + "|" + Word(action) + "|" + Word(state) + "|" + utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

        /// <summary>A trail line read back (pure): null when empty or garbled.</summary>
        internal static TrailSeen ParseTrail(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var p = text.Trim().Split('|');
            if (p.Length != 4 || p[1].Trim().Length == 0) return null;
            if (!DateTime.TryParse(p[3].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var utc)) return null;
            return new TrailSeen { Where = p[0].Trim(), Action = p[1].Trim(), State = p[2].Trim(), Utc = utc.ToUniversalTime() };
        }

        /// <summary>"pid|utc" (pure).</summary>
        internal static string RunningLine(int pid, DateTime utc)
            => pid.ToString(CultureInfo.InvariantCulture) + "|" + utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

        /// <summary>The running flag read back (pure): null when empty or garbled.</summary>
        internal static (int Pid, DateTime Utc)? ParseRunning(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var p = text.Trim().Split('|');
            if (p.Length != 2) return null;
            if (!int.TryParse(p[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid) || pid <= 0) return null;
            if (!DateTime.TryParse(p[1].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var utc)) return null;
            return (pid, utc.ToUniversalTime());
        }

        /// <summary>
        /// What a running flag left from the last session means (pure): null when there is none, it is this process's own,
        /// or its CorelDRAW is still running (<paramref name="alive"/>); else the log line, with the last DeepCarve action
        /// (the trail) when it was made in that session.
        /// </summary>
        internal static string UncleanReport(string runningText, string trailText, int myPid, Func<int, bool> alive)
        {
            var r = ParseRunning(runningText);
            if (r == null) return null;
            var (pid, started) = r.Value;
            if (pid == myPid) return null;
            if (alive != null && alive(pid)) return null;
            var t = ParseTrail(trailText);
            string last;
            if (t == null || t.Utc < started.AddSeconds(-1)) last = "none in that session";
            else
            {
                var state = t.State == "running" ? "still running" : t.State == "crashed" ? "an error nobody caught" : "finished";
                last = t.Where + " " + t.Action + " (" + state + ") at " + Local(t.Utc);
            }
            return "safety: CorelDRAW closed unexpectedly last time (started " + Local(started) + "); last DeepCarve action: " + last;
        }

        private static string Local(DateTime utc) => utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ files

        private static string Read(string name) => ReadPath(PathOf(name));

        private static string ReadPath(string f)
        {
            try { return f != null && File.Exists(f) ? File.ReadAllText(f) : null; }
            catch { return null; }
        }

        // a plain write: the system keeps it if CorelDRAW dies a moment later (only a power cut could lose it)
        private static void Write(string name, string text)
        {
            try
            {
                var f = PathOf(name);
                if (f == null) return;
                Directory.CreateDirectory(Folder);
                File.WriteAllText(f, text ?? "");
            }
            catch { }
        }
    }
}
