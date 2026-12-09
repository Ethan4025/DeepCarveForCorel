using System;
using System.Diagnostics;

namespace DeepCarve.Corel.Tools
{
    /// <summary>A clock in milliseconds (the real one, or a fake one in the self-test).</summary>
    internal interface IWindowClock
    {
        double NowMs { get; }
    }

    /// <summary>The real clock.</summary>
    internal sealed class WindowClock : IWindowClock
    {
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        public double NowMs => _sw.Elapsed.TotalMilliseconds;
    }

    /// <summary>
    /// When the DeepCarve window reads the drawing again. CorelDRAW's events only call <see cref="Event"/> (they never read
    /// the drawing: that crashed CorelDRAW before); a timer calls <see cref="Tick"/> and refreshes when it says so.
    /// Rules (build plan 4.4):
    ///   - each event restarts a 120 ms wait; never more than 400 ms from the first event to a refresh;
    ///   - hidden: no refresh, one when shown again;
    ///   - while a DeepCarve tool runs, a window change runs, or within 300 ms of a drawing closing: wait;
    ///   - after the window's own change: one refresh; an event in the next 150 ms (maybe its echo, maybe the user picking
    ///     another shape) is not dropped: it is owed and comes when the 150 ms are over.
    /// Pure: the self-test drives it with a fake clock.
    /// </summary>
    internal sealed class WindowCoalescer
    {
        public const double Quiet = 120, MaxWait = 400, Echo = 150, AfterClose = 300;

        private readonly IWindowClock _clock;
        private bool _dirty, _missed, _own;
        private double _first, _last, _echoUntil = double.NegativeInfinity, _closedAt = double.NegativeInfinity;

        public WindowCoalescer(IWindowClock clock) { _clock = clock ?? new WindowClock(); }

        /// <summary>The window is not shown (closed, or behind another docker's tab).</summary>
        public bool Hidden { get; set; }
        /// <summary>A DeepCarve tool is working (ToolKit), or CorelDRAW's events are off.</summary>
        public bool Running { get; set; }
        /// <summary>A window call is being handled.</summary>
        public bool Busy { get; set; }

        /// <summary>True while a refresh is owed (now or after a wait).</summary>
        public bool Pending => _dirty || _missed;

        /// <summary>A CorelDRAW event: selection, shape or page change.</summary>
        public void Event()
        {
            double now = _clock.NowMs;
            if (_own) return;   // the refresh EndOwn asks for reads after it
            if (now < _echoUntil)
            {
                // maybe the echo of the window's own change, maybe a new selection: owed, due when the echo time is over
                if (!_dirty) { _dirty = true; _first = _last = _echoUntil - Quiet; }
                return;
            }
            if (!_dirty) _first = now;
            _dirty = true;
            _last = now;
        }

        /// <summary>A drawing is closing: nothing is read for 300 ms.</summary>
        public void Closing()
        {
            _closedAt = _clock.NowMs;
            Event();
        }

        /// <summary>The window is about to change the drawing itself: its own events are not news.</summary>
        public void BeginOwn() { _own = true; }

        /// <summary>The window's change is done: one refresh now; events in the next 150 ms wait until it is over.</summary>
        public void EndOwn()
        {
            _own = false;
            double now = _clock.NowMs;
            _echoUntil = now + Echo;
            _dirty = true;
            _first = _last = now - MaxWait;   // due at once
        }

        /// <summary>The window was shown again: the refresh it missed while hidden comes now.</summary>
        public void Shown()
        {
            Hidden = false;
            if (!_missed) return;
            _missed = false;
            _dirty = true;
            _first = _last = _clock.NowMs - MaxWait;
        }

        /// <summary>When the next refresh is due (ms on the clock), or null when none is owed.</summary>
        public double? Due => _dirty ? Math.Min(_last + Quiet, _first + MaxWait) : (double?)null;

        /// <summary>Called by the timer. True when the window should read the drawing now.</summary>
        public bool Tick()
        {
            if (!_dirty) return false;
            double now = _clock.NowMs;
            if (Hidden) { _missed = true; _dirty = false; return false; }
            if (Running || Busy || _own || now < _closedAt + AfterClose) return false;   // still owed: asked again on the next tick
            if (now + 1e-9 < Due.Value) return false;
            _dirty = false;
            return true;
        }
    }
}
