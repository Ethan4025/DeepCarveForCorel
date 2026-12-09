using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DeepCarve.Corel
{
    /// <summary>
    /// Keeps DeepCarve's floating windows inside CorelDRAW's window area (<see cref="WindowFit"/>) after the user moves
    /// or sizes them, and when CorelDRAW's window is moved, sized, maximized or restored. One timer, running only while a
    /// watched window exists: every 0.4 s while one shows, every 2 s while none does. Cheap: Win32 reads only (CorelDRAW's
    /// window handle and "is this a CorelDRAW frame" are kept, see <see cref="WindowFitNative"/>), and a window is only
    /// fitted when one of the rectangles changed. It never fights a drag (nothing is done while a window is being moved or
    /// the left mouse button is down), does nothing while CorelDRAW is minimized, and never moves a docked docker
    /// (CorelDRAW's own frame windows).
    ///
    /// Each window has a wanted place: the place and size the user (or DeepCarve) last gave it. Windows are always fitted
    /// from that, not from where they are now, so a window made smaller for a small CorelDRAW grows back when CorelDRAW is
    /// made large again. A rectangle the keeper did not set itself (the user moved it, or DeepCarve or WPF did) becomes the
    /// new wanted place.
    /// </summary>
    internal static class FloatKeeper
    {
        private sealed class Entry
        {
            public object Key;
            public Func<IntPtr> Window;
            public double MinW, MinH;
            public bool Own;            // a DeepCarve window (not a CorelDRAW docker frame): no floating test
            public string Name;
            public Action BeforeSize;   // e.g. a dialog that sizes itself to its content stops doing so
            public ScreenBox? Want;     // the place the user or DeepCarve last chose
            public ScreenBox? Last;     // where the keeper last saw (or put) the window
            public ScreenBox? Bounced;  // the rectangle the window had before the keeper's last fit
            public int Fights;          // times in a row the window went straight back to Bounced
            public int Gone;            // ticks in a row its window did not exist
        }

        private const int FastMs = 400, SlowMs = 2000, MaxFights = 3, GoneTicks = 10;

        private static readonly List<Entry> _entries = new List<Entry>();
        private static DispatcherTimer _timer;
        private static string _last;

        /// <summary>
        /// Watches a docker: while it is loaded and shows, its top window is kept inside CorelDRAW's area when it floats
        /// (docked: never touched). Call once, from the docker's constructor.
        /// </summary>
        internal static void Watch(FrameworkElement docker, string name)
        {
            if (docker == null) return;
            void Update()
            {
                try
                {
                    if (docker.IsLoaded && docker.IsVisible)
                        Track(docker, () => WebHost.RootWindow(docker), docker.MinWidth, docker.MinHeight, false, name);
                    else Untrack(docker);
                }
                catch (Exception ex) { Log.Write("fit: " + name + " not watched: " + ex.Message); }
            }
            docker.Loaded += (s, e) => Update();
            docker.Unloaded += (s, e) => Update();
            docker.IsVisibleChanged += (s, e) => Update();
        }

        /// <summary>
        /// Keeps one of DeepCarve's own WPF windows (a dialog, the sign-in) inside CorelDRAW's area: fitted once it has
        /// its size and place, again when the user ends a move or a resize, and while it shows. A window that sizes itself
        /// to its content stops doing so when it has to be made smaller (else WPF would size it back, again and again).
        /// </summary>
        internal static void KeepInside(Window w, string name)
        {
            if (w == null) return;
            IntPtr Handle() { try { return new WindowInteropHelper(w).Handle; } catch { return IntPtr.Zero; } }
            void Manual() { if (w.SizeToContent != SizeToContent.Manual) w.SizeToContent = SizeToContent.Manual; }
            void Keep() => Track(w, Handle, Min(w.MinWidth), Min(w.MinHeight), true, name, null, Manual);
            // crash review 2026-12-09: runs inside the window's own messages (moved, shown): never an error out of it
            void Fit(string why) { try { Keep(); FitNow(w, why); } catch (Exception ex) { Log.Write("fit: " + name + " not fitted: " + ex.Message); } }
            w.SourceInitialized += (s, e) =>
            {
                try
                {
                    HwndSource.FromHwnd(Handle())?.AddHook((IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
                    {
                        if (msg == 0x0232 /* WM_EXITSIZEMOVE */) Fit("moved");
                        return IntPtr.Zero;
                    });
                }
                catch (Exception ex) { Log.Write("fit: " + name + " not hooked: " + ex.Message); }
            };
            // after WPF has placed it (centre on the owner) and sized it to its content
            w.Loaded += (s, e) => w.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Fit("opened")));
            w.ContentRendered += (s, e) => Fit("shown");
            w.IsVisibleChanged += (s, e) =>
            {
                try
                {
                    if (w.IsVisible) Keep();
                    else Untrack(w);
                }
                catch (Exception ex) { Log.Write("fit: " + name + " not watched: " + ex.Message); }
            };
            w.Closed += (s, e) => Untrack(w);
        }

        /// <summary>
        /// Starts keeping a window inside CorelDRAW's area. Called again, its values are updated and its wanted place is
        /// kept. <paramref name="want"/>: the place it should have (e.g. the remembered one); none: where it is now.
        /// </summary>
        internal static void Track(object key, Func<IntPtr> window, double minDipW, double minDipH, bool own, string name,
            ScreenBox? want = null, Action beforeSize = null)
        {
            if (key == null || window == null) return;
            var e = Find(key);
            if (e == null) { e = new Entry { Key = key }; _entries.Add(e); }
            e.Window = window; e.MinW = Min(minDipW); e.MinH = Min(minDipH); e.Own = own; e.Name = name ?? "window";
            if (beforeSize != null) e.BeforeSize = beforeSize;
            if (want != null && !want.Value.Empty) SetWant(e, want.Value);
            _last = null;   // fitted on the next tick
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher) { Interval = TimeSpan.FromMilliseconds(FastMs) };
                _timer.Tick += (s, a) => Tick();
            }
            Speed(true);
            if (!_timer.IsEnabled) _timer.Start();
        }

        /// <summary>Stops keeping a window inside CorelDRAW's area.</summary>
        internal static void Untrack(object key)
        {
            _entries.RemoveAll(x => ReferenceEquals(x.Key, key));
            if (_entries.Count == 0 && _timer != null) _timer.Stop();
        }

        /// <summary>DeepCarve chose a place for a watched window (e.g. Shape Builder large or small): it is the wanted
        /// place from now on. Nothing when the window is not watched.</summary>
        internal static void Want(object key, ScreenBox want)
        {
            var e = Find(key);
            if (e != null && !want.Empty) { SetWant(e, want); _last = null; }
        }

        /// <summary>The wanted place of a watched window (what the user or DeepCarve last chose, not the place it was
        /// fitted to); null when it is not watched or not known.</summary>
        internal static ScreenBox? WantOf(object key) => Find(key)?.Want;

        /// <summary>
        /// Fits a watched window now (e.g. the user ended a move or a resize: that place becomes the wanted one, then it
        /// is fitted). False when the window is not watched (nothing done).
        /// </summary>
        internal static bool FitNow(object key, string why)
        {
            var e = Find(key);
            if (e == null) return false;
            try
            {
                IntPtr h;
                try { h = e.Window(); } catch { return true; }
                // a place the keeper did not set is the wanted one, also when it cannot be fitted now
                var cur = WindowFitNative.Rect(h);
                if (cur != null && (e.Last == null || !WindowFit.Same(cur.Value, e.Last.Value))) e.Want = cur;
                var main = WindowFitNative.CorelMain();
                if (main == IntPtr.Zero || WindowFitNative.Minimized(main)) return true;
                if (!WindowFitNative.Showing(h) || h == main) return true;
                if (!e.Own && !WindowFitNative.IsFloatingDocker(h, main)) return true;
                Fit(e, h, " " + why);
            }
            catch (Exception ex) { Log.Write("fit: " + e.Name + " " + why + " failed: " + ex.Message); }
            return true;
        }

        private static Entry Find(object key) => key == null ? null : _entries.Find(x => ReferenceEquals(x.Key, key));

        private static void SetWant(Entry e, ScreenBox want)
        {
            e.Want = want;
            IntPtr h = IntPtr.Zero;
            try { h = e.Window(); } catch { }
            e.Last = WindowFitNative.Rect(h);   // where it is now is the keeper's own doing, not a new wanted place
            e.Bounced = null; e.Fights = 0;
        }

        // the window's own smallest size, or 280 x 280 when it has none
        private static double Min(double v) => double.IsNaN(v) || double.IsInfinity(v) || v < 1 ? 280 : v;

        private static void Speed(bool fast)
        {
            if (_timer == null) return;
            var want = TimeSpan.FromMilliseconds(fast ? FastMs : SlowMs);
            if (_timer.Interval != want) _timer.Interval = want;
        }

        // one window: a rectangle the keeper did not set is the new wanted place; then fitted from the wanted place
        private static void Fit(Entry e, IntPtr h, string why)
        {
            var now = WindowFitNative.Rect(h);
            if (now == null) return;
            var cur = now.Value;
            if (e.Last == null || !WindowFit.Same(cur, e.Last.Value))
            {
                // went straight back to where it was before the last fit (WPF or CorelDRAW sizes it themselves): after a
                // few times it is left there, so the two never fight every 0.4 s
                if (e.Bounced != null && WindowFit.Same(cur, e.Bounced.Value)) e.Fights++;
                else e.Fights = 0;
                e.Want = cur;
            }
            if (e.Fights >= MaxFights)
            {
                if (e.Fights == MaxFights) { Log.Write("fit " + e.Name + ": the window keeps going back to " + cur + "; left there"); e.Fights++; }
                e.Last = cur;
                return;
            }
            if (WindowFitNative.FitFrom(h, e.Want, e.MinW, e.MinH, e.Name + why, e.BeforeSize)) e.Bounced = cur;
            e.Last = WindowFitNative.Rect(h);
        }

        private static void Tick()
        {
            try
            {
                // windows that are gone (and were not told to stop) are dropped; the timer stops with the last one
                var main = WindowFitNative.CorelMain();
                bool floating = false;
                foreach (var e in _entries.ToArray())
                {
                    IntPtr h;
                    try { h = e.Window(); } catch { h = IntPtr.Zero; }
                    if (h == IntPtr.Zero || !WindowFitNative.Exists(h))
                    {
                        if (++e.Gone >= GoneTicks) Untrack(e.Key);
                        continue;
                    }
                    e.Gone = 0;
                    if (main != IntPtr.Zero && h != main && WindowFitNative.Showing(h)
                        && (e.Own || WindowFitNative.IsFloatingDocker(h, main))) floating = true;
                }
                if (_entries.Count == 0) return;
                // nothing floats and shows (only docked or hidden dockers, CorelDRAW minimized or not known): every 2 s only
                Speed(floating);
                if (!floating) return;
                if (WindowFitNative.Minimized(main) || WindowFitNative.UserMoving(main)) return;
                var sig = Signature(main);
                if (sig == _last) return;
                foreach (var e in _entries.ToArray())
                {
                    IntPtr h;
                    try { h = e.Window(); } catch { continue; }
                    if (!WindowFitNative.Showing(h) || h == main) continue;
                    if (!e.Own && !WindowFitNative.IsFloatingDocker(h, main))
                    {
                        e.Want = null; e.Last = null; e.Bounced = null; e.Fights = 0;   // docked: CorelDRAW's own
                        continue;
                    }
                    Fit(e, h, "");
                }
                _last = Signature(main);
            }
            catch (Exception ex) { Log.Write("fit: keep failed: " + ex.Message); }
        }

        // CorelDRAW's window, its inside, maximized or not, and every watched window: a change means fit again
        private static string Signature(IntPtr main)
        {
            var parts = new List<string>
            {
                WindowFitNative.Rect(main)?.ToString(), WindowFitNative.ClientOnScreen(main)?.ToString(),
                WindowFitNative.Maximized(main) ? "max" : "normal"
            };
            foreach (var e in _entries)
            {
                IntPtr h;
                try { h = e.Window(); } catch { h = IntPtr.Zero; }
                parts.Add(h.ToString() + ":" + (WindowFitNative.Showing(h) ? WindowFitNative.Rect(h)?.ToString() : "-"));
            }
            return string.Join("|", parts);
        }
    }
}
