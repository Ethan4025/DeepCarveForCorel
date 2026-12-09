using System;
using System.Collections.Generic;

namespace DeepCarve.Corel.Models
{
    /// <summary>
    /// Minimal order shape for Phase 0/1. The order carries family/inscription data and a
    /// set of pieces (line items). Identity is the Order ID; each piece is Order-ID + item no.
    /// </summary>
    public class OrderSummary
    {
        public string OrderId { get; set; }            // e.g. "0002-26-0052"
        public string FamilyLastName { get; set; }
        public string Organization { get; set; }
        public string Status { get; set; }             // Draft / Pending / Need to Revise / Proof in Process / Rejected / Approved
        public DateTime? ReceivedOn { get; set; }

        // ---- DeepCarve (real orders only; a SAMPLE order has none of these) ----
        public int? DesignId { get; set; }             // the order's design in DeepCarve; null = no design yet
        public string DesignNumber { get; set; }       // "0002-26-0356"
        public string ReferenceDesign { get; set; }    // a reference design number typed on the order (not a DeepCarve design)
        public string DeepCarveStatus { get; set; }    // the order status as DeepCarve gives it: "Production", "Revise" ...
        public bool IsSample { get; set; }             // true for the built-in sample orders (shown while signed out)

        /// <summary>
        /// "Changed in DeepCarve": what changed in this order's pieces since this PC last opened it, in plain words, as the
        /// last order list read found it (Connection\OrderWatch.cs); null when nothing changed or the order was never opened
        /// here. The page shows a notice on the order's row and in its details until the order is opened.
        /// </summary>
        public List<string> ChangedInDeepCarve { get; set; }

        /// <summary>
        /// Proof version: how many times a proof has come back through on a revision or change
        /// request (0 = no proof has come back yet).
        /// </summary>
        public int ProofVersion { get; set; }

        // Inscription data captured in the DeepCarve order-entry flow (names, dates, date format).
        public Inscription Inscription { get; set; } = new Inscription();

        public List<LineItem> Items { get; set; } = new List<LineItem>();
    }

    public class Inscription
    {
        public List<string> Names { get; set; } = new List<string>();
        public List<string> Dates { get; set; } = new List<string>();
        public string DateFormat { get; set; }         // e.g. "MMM d, yyyy"
        public string Other { get; set; }              // epitaph / additional inscription text
    }
}
