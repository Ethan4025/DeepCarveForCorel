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
                var _ = Connection.StartAsync();
            }
        }
    }
}
