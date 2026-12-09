using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Models;

namespace DeepCarve.Corel.Connection
{
    /// <summary>
    /// The single seam between the add-on and DeepCarve ("ISyncClient" in the architecture doc).
    /// Everything that talks to DeepCarve goes through this interface, so when the design/production
    /// modules are rewritten — or an official API replaces the session-bridge — only the
    /// implementation changes, not the rest of the add-on.
    /// </summary>
    public interface IDeepCarveClient
    {
        /// <summary>True while someone is signed in to DeepCarve. Signed out, the orders are SAMPLE orders.</summary>
        bool IsConnected { get; }

        /// <summary>The signed-in user; null when signed out.</summary>
        AccountInfo Account { get; }

        /// <summary>The DeepCarve site in use: "deepcarve.online" (production; the beta site is no longer used).</summary>
        string Site { get; }

        /// <summary>Raised when someone signs in or out (on any thread).</summary>
        event EventHandler ConnectionChanged;

        /// <summary>Connect on launch: reads the DeepCarve sign-in kept by the browser, if there is one.</summary>
        Task ConnectAsync(CancellationToken ct = default);

        /// <summary>Hourly heartbeat. Returns false if the sign-in is gone.</summary>
        Task<bool> HeartbeatAsync(CancellationToken ct = default);

        /// <summary>Opens DeepCarve's sign-in page in a window. False when the user closed it without signing in.</summary>
        Task<bool> SignInAsync(CancellationToken ct = default);

        /// <summary>Signs out on this PC.</summary>
        Task SignOutAsync(CancellationToken ct = default);

        // ---- Phase 1: orders -------------------------------------------------
        Task<IReadOnlyList<OrderSummary>> SearchOrdersAsync(string query, CancellationToken ct = default);
        Task<OrderSummary> GetOrderAsync(string orderId, CancellationToken ct = default);

        /// <summary>Reads the orders from DeepCarve again (they are otherwise kept for about two minutes).</summary>
        Task<IReadOnlyList<OrderSummary>> RefreshOrdersAsync(CancellationToken ct = default);

        // ---- Phase 2: proofs (order-level or item-level) ---------------------
        /// <summary>
        /// Adds a saved file to the order's Documents in DeepCarve, in the slot named <paramref name="slotName"/>
        /// ("Design Proof" for proofs, "Cut File" for plot files: Connection\OrderDocuments.cs). Works for every real
        /// order, with or without a design in DeepCarve. Never throws for a refusal or a network fault: the result says
        /// in plain words why the file was not uploaded. <paramref name="uploadName"/> is the file name DeepCarve shows
        /// (default: the file's own). The result's MediaId is the id DeepCarve gave the document file.
        /// </summary>
        Task<ProofUploadResult> UploadOrderDocumentAsync(string orderId, string slotName, string filePath, string uploadName = null, CancellationToken ct = default);

        /// <summary>
        /// The same upload into the order's Documents, into the slot with the id <paramref name="slotId"/> (no look-up by
        /// name: some slot names, like "Etching", are found in more than one group). Used for ceramic and etching
        /// pictures (Proofs\PictureService.cs, PictureSlots.Table). <paramref name="slotName"/> is for messages only.
        /// Never throws for a refusal or a network fault.
        /// </summary>
        Task<ProofUploadResult> UploadOrderDocumentToSlotAsync(string orderId, int slotId, string slotName, string filePath, string uploadName = null, CancellationToken ct = default);

        /// <summary>
        /// Records a submitted proof against its order (version number, and "Proof in Process" on the
        /// pieces it covers when it was sent) and returns the updated order.
        /// </summary>
        Task<OrderSummary> RecordProofAsync(Proofs.ProofRecord proof, CancellationToken ct = default);

        /// <summary>The DeepCarve rules for which services on which item types need extra plot files.</summary>
        Task<System.Collections.Generic.IReadOnlyList<PlotRule>> GetPlotRulesAsync(CancellationToken ct = default);

        /// <summary>Records a saved plot job against its line item and returns the updated order.</summary>
        Task<OrderSummary> RecordPlotAsync(Proofs.PlotRecord plot, CancellationToken ct = default);

        // ---- time tracker: order notes ------------------------------------------
        /// <summary>
        /// Adds a note to the order in DeepCarve (the design time from Orders\OrderTimer); signed out, nothing is
        /// sent. Never throws for a refusal or a network fault; the result says why.
        /// </summary>
        Task<OrderNoteResult> AddOrderNoteAsync(string orderId, string text, CancellationToken ct = default);
    }

    /// <summary>How adding a note to an order in DeepCarve went.</summary>
    public sealed class OrderNoteResult
    {
        public bool Ok { get; set; }
        /// <summary>notSupported | notSignedIn | sample | network | refused | error (empty when Ok).</summary>
        public string Reason { get; set; }
        public string Message { get; set; }            // plain words for the user

        public static OrderNoteResult Fail(string reason, string message)
            => new OrderNoteResult { Ok = false, Reason = reason, Message = message };
    }

    /// <summary>How an upload to DeepCarve went (a proof or a plot file, into the order's documents).</summary>
    public sealed class ProofUploadResult
    {
        public bool Ok { get; set; }
        public string MediaId { get; set; }            // the id DeepCarve gave the uploaded file (the document file id)
        public string MediaUrl { get; set; }           // where DeepCarve keeps it, when its answer says (https only), for a download later
        /// <summary>notSignedIn | noOrder | noFile | format (DeepCarve does not take this file) | refused | tooBig | network | timeout | sample | error (empty when Ok).</summary>
        public string Reason { get; set; }
        public string Message { get; set; }            // plain words for the user

        public static ProofUploadResult Fail(string reason, string message)
            => new ProofUploadResult { Ok = false, Reason = reason, Message = message };
    }
}
