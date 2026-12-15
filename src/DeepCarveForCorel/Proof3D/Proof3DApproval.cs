using System.Threading.Tasks;
using DeepCarve.Corel.Connection;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// The 3D model as part of the order's approval in DeepCarve (owner, 2026-12-15: "It will be part of the approval
    /// document for deepcarve and needs to be able to be exported from Corel"). Make AR file with "Add to approval" ticked
    /// saves the .glb in the order's proofs\3D folder as before, then adds it to the order's documents: the place
    /// "3D Model" when DeepCarve has one, else "Design Proof" (where the proof the customer approves goes). The .usdz stays
    /// on this PC. A refusal never undoes the saved files. What deepcarve.online should do with it (show it on the approval
    /// page, print its picture on the shop copy and order) is in docs\DesignOnlineConnections.html (Google Doc "Connecting deepcarve.design and deepcarve.online").
    /// </summary>
    internal static class Proof3DApproval
    {
        /// <summary>The places tried, in order.</summary>
        public static readonly string[] Slots = { OrderDocuments.Model3D, OrderDocuments.DesignProof };

        public sealed class Result
        {
            public bool Ok;
            public string Slot;       // where it went (or was last tried)
            public string Reason;     // the upload's reason when not Ok
            public string Message;    // for the user
        }

        public static async Task<Result> SendAsync(IDeepCarveClient client, string order, string glbPath)
        {
            if (client == null || !client.IsConnected) return Words(null, null);
            ProofUploadResult r = null;
            string slot = null;
            foreach (var s in Slots)
            {
                slot = s;
                r = await client.UploadOrderDocumentAsync(order, s, glbPath);
                if (r == null || r.Ok || r.Reason != "noSlot") break;
            }
            return Words(r, slot);
        }

        /// <summary>The outcome in words (pure). r null: nobody is signed in.</summary>
        public static Result Words(ProofUploadResult r, string slot)
        {
            if (r == null)
                return new Result { Ok = false, Reason = "notSignedIn", Message = "Not added to the order's approval: sign in to DeepCarve, then Make AR file again." };
            if (r.Ok)
                return new Result { Ok = true, Slot = slot, Message = "The 3D model (.glb) was added to the order's approval in DeepCarve (" + slot + ")." };
            var why = (r.Message ?? "").Trim();
            return new Result { Ok = false, Slot = slot, Reason = r.Reason,
                Message = "The 3D model was not added to the order's approval in DeepCarve" + (why.Length > 0 ? ": " + why.TrimEnd('.') + "." : ".") + " It is saved on this PC." };
        }
    }
}
