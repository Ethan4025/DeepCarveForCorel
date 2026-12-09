using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DeepCarve.Corel.Proofs;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.Orders
{
    /// <summary>
    /// Proof versions per order, read from the proofs saved on this PC (proofs.json, read only; SAMPLE proofs are left
    /// out). A version saved more than once (one proof per piece, or saved again) counts once, at its first save.
    /// Version 1 is the first design; every later version is a revision (version 2 = revision 1...).
    /// Read again whenever proofs.json changes.
    /// </summary>
    public static class ProofRevisions
    {
        /// <summary>Setting: an order with this many revisions or more is flagged on the Design time card.</summary>
        public const string ManyKey = "time.many-revisions";

        private static readonly object Gate = new object();
        private static DateTime _stamp = DateTime.MinValue;
        private static Dictionary<string, List<DateTime>> _times = new Dictionary<string, List<DateTime>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Revisions from this number on are flagged (default 4).</summary>
        public static int ManyAt => Math.Max(1, (int)Math.Round(ToolSettings.Number(ManyKey, 4)));

        /// <summary>When each proof version of the order was first saved, oldest first (empty when none).</summary>
        public static List<DateTime> ProofTimes(string orderId)
        {
            if (string.IsNullOrWhiteSpace(orderId)) return new List<DateTime>();
            lock (Gate)
            {
                Refresh();
                return _times.TryGetValue(orderId, out var l) ? l.ToList() : new List<DateTime>();
            }
        }

        /// <summary>How many proof versions of the order were saved on this PC.</summary>
        public static int ProofCount(string orderId) => ProofTimes(orderId).Count;

        /// <summary>"First design" for 0, "Revision 2" for 2.</summary>
        public static string Label(int revision) => revision <= 0 ? "First design" : "Revision " + revision;

        private static void Refresh()
        {
            string path;
            try { path = Path.Combine(ProofService.ProofRoot, "proofs.json"); } catch { return; }
            DateTime stamp;
            try { stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; } catch { return; }
            if (stamp == _stamp && stamp != DateTime.MinValue) return;
            var map = new Dictionary<string, List<DateTime>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var g in new ProofService(null).List(null).Where(p => p != null && !p.Sample && !string.IsNullOrEmpty(p.OrderId))
                                                         .GroupBy(p => p.OrderId, StringComparer.OrdinalIgnoreCase))
                {
                    map[g.Key] = g.GroupBy(p => p.Version)
                                  .Select(v => v.Select(p => Parse(p.CreatedAt)).Min())
                                  .OrderBy(t => t).ToList();
                }
                _times = map;
                _stamp = stamp;
            }
            catch (Exception ex) { Log.Write("revisions: proofs not read: " + ex.Message); }
        }

        private static DateTime Parse(string s) =>
            DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var t) ? t : DateTime.MinValue;
    }
}
