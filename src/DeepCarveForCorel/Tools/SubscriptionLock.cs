using System;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The subscription lock at every place a DeepCarve tool is run: the tool runner (toolbars, DeepCarve menu, Tools
    /// docker buttons), the Tools docker panels, the Shape Builder, the Settings changes, proofs / plot files / uploads in
    /// the main docker, and DeepCarve Files. Every one of them asks <see cref="Open"/> (or <see cref="Check"/> for a
    /// CorelDRAW tool run, which also shows the message with a Sign in button).
    ///
    /// The decision itself is made in one place only: the license policy of this build (Policy\ILicensePolicy.cs) when it
    /// has a rule of its own, else <c>DeepCarve.Shared.Subscription.Allowed</c> (src\Shared\Subscription.cs).
    /// While DeepCarve's subscription check is switched off there (its compile-time switch), that answers "allowed" every
    /// time and nothing here changes anything for the user.
    ///
    /// Never locked: signing in and out, Help, opening the dockers, reading the user's own saved files, and anything that
    /// runs on CorelDRAW's document events (saving, opening, the granite put back around a save). CorelDRAW and the
    /// drawings are never touched by the lock.
    /// </summary>
    internal static class SubscriptionLock
    {
        /// <summary>The one plain message shown when the tools are locked (Subscription.Message).</summary>
        public static string Message => global::DeepCarve.Shared.Subscription.Message;

        /// <summary>Test only: while true, <see cref="Open"/> says closed (set and cleared by WindowLiveTest).</summary>
        internal static bool TestClosed;

        /// <summary>
        /// True when the DeepCarve tools may be used now. False with <paramref name="why"/> = the plain message for the user
        /// (the short reason Subscription gives is for the log only). A check that fails unexpectedly counts as locked.
        /// </summary>
        public static bool Open(out string why)
        {
            // the DeepCarve window's live check (WindowLiveTest) closes it for one call; nothing is saved
            if (TestClosed) { why = Message; return false; }
            // the license policy of this build decides first when it has its own rule (Policy\ILicensePolicy.cs)
            try { if (Policy.LicensePolicy.Current.Decides(out var policyOpen, out var policyWords)) { why = policyOpen ? null : policyWords; return policyOpen; } }
            catch (Exception ex) { Log.Write("license: check failed: " + ex.GetType().Name); why = Message; return false; }
            try
            {
                if (global::DeepCarve.Shared.Subscription.Allowed(out var reason)) { why = null; return true; }
                if (!string.IsNullOrWhiteSpace(reason)) LogReason(reason);
                RefreshSoon();
                why = Message;
            }
            catch (Exception ex)
            {
                Log.Write("subscription: check failed: " + ex.GetType().Name + ": " + ex.Message);
                why = Message;
            }
            return false;
        }

        /// <summary>True when the DeepCarve tools may be used now.</summary>
        public static bool IsOpen => Open(out _);

        /// <summary>
        /// For a tool run inside CorelDRAW (toolbar, menu, tool button): true when it may run. Locked, it shows the message
        /// with a Sign in button and returns false. Nothing in the drawing is changed either way.
        /// </summary>
        public static bool Check(string title)
        {
            if (Open(out var why)) return true;
            if (Policy.LicensePolicy.Current.Prompt()) return false;   // the policy's own prompt, when it has one
            Log.Write("subscription: locked: " + (title ?? "a tool"));
            try
            {
                if (Tools.ToolDialogs.Choose(string.IsNullOrWhiteSpace(title) ? "DeepCarve" : title, why, "Sign in") == 0) SignIn();
            }
            catch (Exception ex) { Log.Write("subscription: message not shown: " + ex.Message); }
            return false;
        }

        /// <summary>A second guard deep in the tool code: throws a plain note (ToolStop) when locked.</summary>
        public static void Require()
        {
            if (!Open(out var why)) throw new Tools.ToolStop(why);
        }

        /// <summary>
        /// The Sign in action of the message, inside CorelDRAW: the DeepCarve Orders docker opens (if it is closed) and shows
        /// DeepCarve's own sign-in window. Signing in is never locked.
        /// </summary>
        public static void SignIn()
        {
            try { Workspace.DeepCarveCommands.Run("signIn"); }
            catch (Exception ex) { Log.Write("subscription: sign in not opened: " + ex.Message); }
        }

        /// <summary>What a page bridge answers for a locked action: { error, locked: true }.</summary>
        public static object Reply(string why) => new { error = why ?? Message, locked = true };

        // ------------------------------------------------------------------ the lock changed

        private static Action _changed;
        private static bool _hooked;
        private static readonly object Gate = new object();

        /// <summary>
        /// Raised when the lock may have changed (a new signed answer, signed out, the offline days used up):
        /// Subscription.Changed, passed on. The pages use it to show or hide their "locked" note.
        /// </summary>
        public static event Action Changed
        {
            add { lock (Gate) { Hook(); _changed += value; } }
            remove { lock (Gate) { _changed -= value; } }
        }

        private static void Raise()
        {
            Action a;
            lock (Gate) a = _changed;
            if (a == null) return;
            foreach (Action one in a.GetInvocationList())
            {
                try { one(); } catch (Exception ex) { Log.Write("subscription: change not shown: " + ex.Message); }
            }
        }

        private static long _lastRefreshTicks;

        // Locked while this program is still signed in (for example the other program, CorelDRAW or DeepCarve Files,
        // signed out and so removed the shared kept answer): one sign-in check in the background, at most once a minute,
        // asks DeepCarve for a fresh signed answer. Only while the lock is really on (never while switched off).
        private static void RefreshSoon()
        {
            if (!global::DeepCarve.Shared.Subscription.IsOn) return;
            var session = AddonRuntime.Session;
            if (session == null || !session.IsSignedIn) return;
            long now = DateTime.UtcNow.Ticks, last = System.Threading.Interlocked.Read(ref _lastRefreshTicks);
            if (now - last < TimeSpan.FromMinutes(1).Ticks) return;
            if (System.Threading.Interlocked.CompareExchange(ref _lastRefreshTicks, now, last) != last) return;
            System.Threading.Tasks.Task.Run(async () =>
            {
                try { await session.RefreshAsync().ConfigureAwait(false); }
                catch (Exception ex) { Log.Write("subscription: sign-in check failed: " + ex.GetType().Name); }
            });
        }

        private static string _lastReason;

        // the reason the tools are locked, in the log once each time it changes (never the token, cookies or e-mail: it has none)
        private static void LogReason(string reason)
        {
            if (reason == _lastReason) return;
            _lastReason = reason;
            Log.Write("subscription: locked: " + reason);
        }

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            global::DeepCarve.Shared.Subscription.Changed += (s, e) => Raise();
            Policy.LicensePolicy.Current.Changed += Raise;
        }
    }
}
