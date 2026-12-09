using System;
using System.Collections.Generic;
using System.Windows.Threading;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel
{
    /// <summary>
    /// Is a DeepCarve tool busy? <see cref="ToolKit.Running"/> covers a tool's work on the drawing,
    /// <see cref="ToolCatalog.Active"/> the whole tool (also while it waits for clicks or shows a dialog), and CorelDRAW's
    /// events being off or Optimization on covers anything else that changes the drawing in one go.
    /// </summary>
    internal static class WindowHooks
    {
        /// <summary>A DeepCarve tool is working on the drawing (wait for ToolFinished before reading it).</summary>
        public static bool ToolRunning
        {
            get
            {
                if (ToolKit.Running || ToolCatalog.Active) return true;
                var app = ToolKit.App;
                if (app == null) return false;
                try { if (!app.EventsEnabled || app.Optimization) return true; } catch { }
                return false;
            }
        }

        /// <summary>
        /// The user is typing in CorelDRAW: the Text tool is in hand or text is being edited. Read on a timer only (never
        /// inside a CorelDRAW event). null: it could not be read. Used by the DeepCarve window's refresh and the order
        /// autosave, which wait while names are typed (2026-12-06: a refresh or save then disturbed the typing).
        /// </summary>
        public static bool? Typing()
        {
            var app = ToolKit.App;
            if (app == null) return false;
            try
            {
                if (app.ActiveTool == cdrTools.cdrToolDrawText) return true;
                var d = app.ActiveDocument;
                return d != null && d.SelectionInfo.IsEditingText;
            }
            catch { return null; }
        }

        /// <summary>
        /// The Text tool in hand and text being edited in place, read apart (the order autosave lets a save through
        /// when the Text tool has been in hand for 5 minutes with nothing edited, bugs batch 2026-12-07). Read on a
        /// timer only. false: it could not be read.
        /// </summary>
        public static bool TextState(out bool textTool, out bool editing)
        {
            textTool = editing = false;
            var app = ToolKit.App;
            if (app == null) return true;
            try
            {
                textTool = app.ActiveTool == cdrTools.cdrToolDrawText;
                var d = app.ActiveDocument;
                editing = d != null && d.SelectionInfo.IsEditingText;
                return true;
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// Watches the selection for the DeepCarve window (build plan 4.4). CorelDRAW's events only mark the window dirty
    /// (<see cref="WindowCoalescer"/>); a 30 ms timer, running only while a refresh is owed, asks the coalescer and has
    /// the newest window read the drawing. Once per CorelDRAW (static); the newest WindowDocker gets the refreshes.
    /// </summary>
    internal static class WindowWatch
    {
        private static WindowCoalescer _co;
        private static DispatcherTimer _timer;
        private static bool _started;
        // a refresh asked for by the window itself (its own change, the page starting, shown again): it comes even with
        // the Text tool in hand (the user is working in the window then, not typing in CorelDRAW)
        private static bool _forced;

        public static WindowCoalescer Coalescer => _co;

        /// <summary>Asked on each refresh: the window that reads and posts.</summary>
        public static Func<WindowDocker> Target;

        public static void Start(Dispatcher dispatcher)
        {
            if (_started) return;
            _started = true;
            _co = new WindowCoalescer(new WindowClock());
            _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(30) };
            _timer.Tick += (s, e) => Tick();

            // every event only marks dirty: the drawing is never read inside a CorelDRAW callback
            DocumentEvents.SelectionChanged += () => Mark(false);
            // a moved or resized stone: the raised letters' stone lookup reads the stones again (WindowPageCache)
            DocumentEvents.ShapeMoved += (d, sh) => { WindowPageCache.StaleStones(); Mark(false); };
            DocumentEvents.ShapeTransformed += (d, sh) => { WindowPageCache.StaleStones(); Mark(false); };
            DocumentEvents.ShapeCreated += (d, sh) => Mark(true);
            DocumentEvents.ShapesDeleted += (d, n) => Mark(true);
            DocumentEvents.PageActivated += (d, p) => Mark(true);
            DocumentEvents.Activated += d => Mark(true);
            DocumentEvents.ToolFinished += d => Mark(true);
            DocumentEvents.Created += d => Mark(true);
            DocumentEvents.Opened += (d, f) => Mark(true);
            DocumentEvents.Closing += d => { WindowPageCache.Stale(); _co.Closing(); Wake(); };
            DocumentEvents.ShapeChanged += (d, s, scope) => Mark(true);
            DocumentEvents.PageChanged += (d, p) => Mark(true);
            Log.Write("window: watching the selection");
        }

        private static void Mark(bool pageChanged)
        {
            if (pageChanged) WindowPageCache.Stale();
            _co?.Event();
            Wake();
        }

        /// <summary>Starts the timer when a refresh is owed (it stops itself when none is).</summary>
        public static void Wake()
        {
            try { if (_timer != null && !_timer.IsEnabled && _co.Pending) _timer.Start(); } catch { }
        }

        /// <summary>The window is about to change the drawing itself.</summary>
        public static void BeginOwn() { _co?.BeginOwn(); }

        /// <summary>The window's change is done: refresh once, ignore its echo for 150 ms.</summary>
        public static void EndOwn()
        {
            WindowPageCache.Stale();
            _co?.EndOwn();
            _forced = true;
            Wake();
        }

        /// <summary>
        /// The user opened the window (WindowFloat.Open) or its page started again: what it missed while hidden comes now,
        /// even with the Text tool in hand. Forced only when a refresh is owed, so no stale force is left behind.
        /// </summary>
        public static void Shown()
        {
            _co?.Shown();
            if (_co != null && _co.Pending) _forced = true;
            try { if (_timer != null) _timer.Interval = TimeSpan.FromMilliseconds(30); } catch { }
            Wake();
        }

        /// <summary>
        /// The window came back on screen by itself (CorelDRAW restored after a minimize or Show desktop): what it missed
        /// comes now, but not forced, so names being typed are not disturbed (review 2026-12-07).
        /// </summary>
        public static void ShownAgain()
        {
            _co?.Shown();
            try { if (_timer != null) _timer.Interval = TimeSpan.FromMilliseconds(30); } catch { }
            Wake();
        }

        /// <summary>Asks for a refresh now (the page started, or asked for the view).</summary>
        public static void Now()
        {
            _co?.BeginOwn();
            _co?.EndOwn();
            _forced = true;
            Wake();
        }

        private static void Tick()
        {
            try
            {
                var w = Target?.Invoke();
                bool shown = w != null && w.ShownNow && !WindowFloat.Ended;
                // shown again without IsVisibleChanged: catch up here
                if (shown && _co.Hidden) _co.Shown();
                _co.Hidden = !shown;
                // hidden, closed for good (CorelDRAW is closing) or no page: the miss is recorded and the timer stops,
                // with no CorelDRAW reads. The floating window raises IsVisibleChanged when shown again, which wakes it
                // (review 2026-12-07: it used to look once a second for the rest of the session)
                if (!shown)
                {
                    _co.Tick();
                    _timer.Stop();
                    return;
                }
                _co.Running = WindowHooks.ToolRunning;
                _co.Busy = w != null && w.Busy;
                w?.ToolBusy(_co.Running && _co.Pending);
                // names being typed with the Text tool: the window is not read nor redrawn now (that disturbed the typing,
                // 2026-12-06). The refresh stays owed; the timer looks every 250 ms and the window catches up as soon as the
                // user picks another tool. Any other tool refreshes as before, and so does the window while it has the
                // keyboard itself (HasKeyboard: the page tells when it gets and loses it), after its own change or when
                // the page starts or is shown again (_forced), and when the tool cannot be read
                bool typing = _co.Pending && !_co.Hidden && !_forced && !(w != null && w.HasKeyboard) && WindowHooks.Typing() == true;
                if (!typing && _co.Tick()) { _forced = false; w?.Refresh(); }
                // stops when nothing is owed
                if (!_co.Pending) { _forced = false; _timer.Stop(); }
                else
                {
                    var every = TimeSpan.FromMilliseconds(typing ? 250 : 30);
                    if (_timer.Interval != every) _timer.Interval = every;
                }
            }
            catch (Exception ex)
            {
                Log.Write("window: refresh failed: " + ex.Message);
                try { if (!_co.Pending) _timer.Stop(); } catch { }
            }
        }
    }
}
