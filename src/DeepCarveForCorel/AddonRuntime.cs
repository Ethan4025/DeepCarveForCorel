using System;
using DeepCarve.Corel.Connection;

namespace DeepCarve.Corel
{
    /// <summary>One connection per CorelDRAW process, shared by every docker instance.</summary>
    internal static class AddonRuntime
    {
        private static readonly object Gate = new object();
        public static IDeepCarveClient Client { get; private set; }
        /// <summary>The DeepCarve sign-in of this process. A host gives it its browser once that exists.</summary>
        public static DeepCarveSession Session { get; private set; }
        public static ConnectionManager Connection { get; private set; }

        private static DeepCarveSession _beta;

        /// <summary>
        /// The stage tabs' sign-in to DeepCarve beta (owner, 2026-12-09: "Production stages from: DeepCarve beta"). Made
        /// the first time it is asked for; it reads its sign-in through the production session's browser (the same cookie
        /// store: cookies are per site), so it needs nothing of its own. Only the stage tabs use it; everything else stays
        /// on production.
        /// </summary>
        public static DeepCarveSession BetaSession
        {
            get
            {
                DeepCarveSession beta;
                lock (Gate) beta = _beta ?? (_beta = new DeepCarveSession(SiteProfile.Beta));
                beta.FollowBrowserOf(Session);
                return beta;
            }
        }

        /// <summary>The session the stage tabs use for a server kept in stage-tabs.json ("deepcarve" or "beta").</summary>
        public static DeepCarveSession Stages(string server)
            => SiteProfile.Of(server).IsProduction ? Session : BetaSession;

        public static void EnsureStarted()
        {
            lock (Gate)
            {
                // owner, 2026-12-09: paint packet for the quote (one field per paint colour with its square inches; the
                // emblem work counts it, Pricing reads it through PaintCount.Source)
                ShapeBuilder.PaintCount.Source = Tools.PaintPacket.ForPiece;
                if (Connection != null) return;
                Log.RotateIfLarge();
                Proofs.ProofService.DeleteOldPreviews();
                var client = new SessionBridgeClient();
                Client = client;
                Session = client.Session;
                Connection = new ConnectionManager(Client);
                AppDomain.CurrentDomain.ProcessExit += (s, e) => Connection.Dispose();
                // owner, 2026-12-09 ("Sync on sign in"): the weekly price copy at a sign-in when one is due (Pricing docker)
                Pricing.PricingSync.Watch(Connection);
                var _ = Connection.StartAsync();
            }
            // the update check (owner, 2026-12-09); only inside CorelDRAW, once per process, never blocking
            Updates.UpdateService.EnsureStarted();
            Policy.LicensePolicy.Current.Start();   // the license policy of this build (Policy\ILicensePolicy.cs)
            Tools.DesignLibrarySync.EnsureStarted();      // the design library from deepcarve.design (granites, paints, leaf), in the background
        }
    }
}
