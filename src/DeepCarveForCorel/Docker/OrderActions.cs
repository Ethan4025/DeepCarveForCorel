using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Models;
using DeepCarve.Corel.Proofs;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The page actions that the Orders docker (WebBridge) and DeepCarve Files (src\DeepCarveFiles\FilesBridge.cs)
    /// answer the same way: the sign-in, the orders, the proof footer, the saved proofs and plot files (listed, uploaded
    /// again, shown in their folder). Each bridge still checks the subscription lock first and answers "ready", the
    /// saves and everything else itself.
    /// </summary>
    internal static class OrderActions
    {
        public static bool Handles(string action)
        {
            switch (action)
            {
                case "getAccount":
                case "proofFooter":
                case "signIn":
                case "signOut":
                case "searchOrders":
                case "refreshOrders":
                case "getOrder":
                case "uploadProof":
                case "uploadPlot":
                case "listPlots":
                case "listProofs":
                case "revealFile":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The answer's payload for one of the <see cref="Handles"/> actions. Throws with plain words, as the bridges' own cases do.</summary>
        /// <param name="onOrdersRead">Told about every order read from DeepCarve (the docker keeps them for the proof info bar); may be null.</param>
        public static async Task<object> RunAsync(string action, JObject payload, IDeepCarveClient client, ProofService proofs,
                                                  Action<IEnumerable<OrderSummary>> onOrdersRead = null)
        {
            payload = payload ?? new JObject();
            switch (action)
            {
                case "getAccount":
                    return WebBridge.ConnectionState(client);
                case "proofFooter":               // the proof sheet's footer: the same sentence as the info bar's approval block
                    return WebBridge.ProofFooter();
                case "signIn":                    // DeepCarve's own sign-in page, in a window; answers when it closes
                {
                    bool signedIn = await client.SignInAsync();
                    return new { connected = client.IsConnected, account = WebBridge.AccountOf(client), site = client.Site,
                                 sample = !client.IsConnected, cancelled = !signedIn };
                }
                case "signOut":
                    await client.SignOutAsync();
                    return WebBridge.ConnectionState(client);
                case "searchOrders":
                {
                    var orders = await client.SearchOrdersAsync((string)payload["q"] ?? string.Empty);
                    onOrdersRead?.Invoke(orders);
                    return new { orders, sample = orders.Count > 0 ? orders[0].IsSample : !client.IsConnected };
                }
                case "refreshOrders":             // read the orders from DeepCarve again, not from the two-minute copy
                {
                    var orders = await client.RefreshOrdersAsync();
                    onOrdersRead?.Invoke(orders);
                    return new { orders, sample = orders.Count > 0 ? orders[0].IsSample : !client.IsConnected };
                }
                case "getOrder":
                {
                    var order = await client.GetOrderAsync((string)payload["orderId"]);
                    onOrdersRead?.Invoke(new[] { order });
                    return new { order };
                }
                case "uploadProof":               // try again for a saved proof that is not in DeepCarve yet
                {
                    var up = await ProofUploader.UploadAsync(client, proofs, proofs.Find((string)payload["proofId"]));
                    return new { proof = up.Proof, upload = UploadReply(up.Ok, up.Message, up.HereOnly) };
                }
                case "uploadPlot":                // try again for a saved plot file that is not in DeepCarve yet
                {
                    var up = await ProofUploader.UploadPlotAsync(client, proofs, proofs.FindPlot((string)payload["plotId"]));
                    return new { plot = up.Plot, upload = UploadReply(up.Ok, up.Message, up.HereOnly) };
                }
                case "listPlots":
                    return new { plots = proofs.ListPlots((string)payload["orderId"]) };
                case "listProofs":
                    return new { proofs = proofs.List((string)payload["orderId"]) };
                case "revealFile":                // show a saved proof or plot file in its folder
                {
                    // FindFile refuses a file that is not in the list or no longer on this PC, with plain words
                    proofs.FindFile((string)payload["kind"], (string)payload["id"], out _, out var shown);
                    System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + shown + "\"");
                    return new { ok = true };
                }
                default:
                    return new { error = "Unknown action '" + action + "'" };
            }
        }

        /// <summary>The { ok, message, hereOnly } part of a proof or plot file answer, after a save or an Upload.</summary>
        internal static object UploadReply(bool ok, string message, bool hereOnly) => new { ok, message, hereOnly };
    }
}
