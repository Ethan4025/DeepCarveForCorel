using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The Order tab: which order the drawing belongs to. Read only, never writes to the server: only GetOrderAsync, with a
    /// 3 s timeout, cached per order for 60 s, and only while the Order tab is open.
    /// </summary>
    internal static class WindowOrder
    {
        // what DeepCarve answered for an order, and how many proofs this PC had saved for it then. Only answers read from
        // the server are kept (60 s); a new proof drops the entry, and old entries are pruned
        private sealed class Hit { public DateTime At; public int Proofs; public string Family, Monument, State; public int Version; }
        private static readonly Dictionary<string, Hit> Cache = new Dictionary<string, Hit>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan Keep = TimeSpan.FromSeconds(60);

        /// <summary>How long the Order tab waits for DeepCarve (one timeout for the call and the wait).</summary>
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(3);

        /// <summary>The order number of the drawing in front, or null.</summary>
        public static string NumberNow()
        {
            try { return ShapeBuilder.SbHost.OrderNow()?.number; } catch { return null; }
        }

        /// <summary>
        /// The Order tab's reply: {order: null} when the drawing has no order, else {order: {no, status:{word,cls},
        /// family, monument, proof:{word,cls}, proofName, orderStatus}}. status is the order's own status from DeepCarve
        /// in the order list's words and colors (<see cref="WindowStatus.Order"/>; none when it could not be read); proof is "Sent" (green) or "Not sent" (orange-yellow).
        /// </summary>
        public static async Task<object> ReadAsync()
        {
            var number = NumberNow();
            if (number == null) return new { order = (object)null };
            // the proofs saved on this PC are read every time (cheap: proofs.json is read again only when it changed)
            int proofs = 0;
            try { proofs = Orders.ProofRevisions.ProofCount(number); } catch { }
            var now = DateTime.UtcNow;
            foreach (var old in Cache.Where(kv => now - kv.Value.At >= Keep).Select(kv => kv.Key).ToList()) Cache.Remove(old);
            if (!Cache.TryGetValue(number, out var hit) || hit.Proofs != proofs)
            {
                hit = null;
                var client = AddonRuntime.Client;   // null until the DeepCarve Orders docker has connected: then only the number shows
                if (client != null && ShapeBuilder.SbPricing.SignedIn)
                {
                    try
                    {
                        using (var cts = new CancellationTokenSource(Wait))
                        {
                            var task = client.GetOrderAsync(number, cts.Token);
                            // the wait ends with the same timeout, also when the call itself does not stop on it
                            var done = await Task.WhenAny(task, Task.Delay(System.Threading.Timeout.Infinite, cts.Token));
                            if (done == task && task.Status == TaskStatus.RanToCompletion && task.Result != null)
                            {
                                var o = task.Result;
                                hit = new Hit { At = DateTime.UtcNow, Proofs = proofs, Family = o.FamilyLastName, State = o.Status, Version = o.ProofVersion };
                                var item = o.Items?.FirstOrDefault(i => i != null && !string.IsNullOrWhiteSpace(i.PieceType));
                                if (item != null) hit.Monument = item.PieceType + (string.IsNullOrWhiteSpace(item.Granite) ? "" : ", " + item.Granite);
                                Cache[number] = hit;   // only an answer read from DeepCarve is kept
                            }
                        }
                    }
                    catch (Exception ex) { Log.Write("window: order not read: " + ex.GetType().Name); }
                }
                if (hit == null) Cache.Remove(number);
            }
            string family = hit?.Family, monument = hit?.Monument, state = hit?.State;
            int version = hit?.Version ?? 0;
            // the order list's words and colors (Design uploaded blue, Confirmed navy...), not DeepCarve's run-together form
            var status = WindowStatus.Order(state);
            var info = new
            {
                order = new
                {
                    no = number,
                    status,
                    orderStatus = status?.word,
                    family,
                    monument,
                    proof = WindowStatus.Of(proofs > 0 ? "Sent" : "Not sent"),
                    proofName = proofs == 0 ? "No proof yet" : Orders.ProofRevisions.Label(proofs - 1),
                    proofVersion = version,
                }
            };
            return info;
        }
    }
}
