using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Artboards;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Orders;
using DeepCarve.Corel.Proofs;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// Save Picture and Make AR file of the 3D Proof (batch p3c, owner 2026-12-07; docs\Proof3D.md).
    ///   chunk       {id, n, of, data}: one piece (base64) of a file the page made (the picture, the .glb, the .usdz).
    ///   savePicture {id, drawing, stones}: the picture becomes a NEW PROOF VERSION of the drawing's order and is uploaded
    ///               at once, through the same save and upload as Make proof (ProofService.Save with the picture as a picked
    ///               file, OrderTimer.ProofSubmitted, RecordProofAsync, ProofUploader.UploadAsync). Refused when there is no
    ///               stone, no order or nobody is signed in (Proof3DStone.SaveRefusal).
    ///   saveAr      {glb, usdz, drawing, stones}: both files checked (Proof3DFiles.CheckGlb / CheckUsdz) and written to the
    ///               order's proofs\3D folder under a numbered name, never replacing a file; the folder then opens. Nothing
    ///               goes to DeepCarve, unless send is true (Add to approval, owner 2026-12-15): then the .glb is also added to
    ///               the order's documents (Proof3DApproval: "3D Model", else "Design Proof").
    /// The drawing is only read (ToolKit.Look) to find its order and to make sure it is the one the page shows.
    /// </summary>
    internal static class Proof3DSave
    {
        // internal since 2026-12-08 (owner): the Shape Builder's Export 3D takes its files from the same pieces (SbExport3D)
        internal static readonly Proof3DFiles.Chunks Pieces = new Proof3DFiles.Chunks(Proof3DFiles.MaxPictureBytes);
        private static bool _saving;

        public const string NoOrderAr = "Save the drawing from its order first (DeepCarve Orders), so the AR files go with the order.";
        public const string Busy = "A picture is being saved. Wait a moment, then try again.";

        public static object Chunk(JObject args)
        {
            var why = Pieces.Add((string)args?["id"], (int?)args?["n"] ?? -1, (int?)args?["of"] ?? 0, (string)args?["data"]);
            if (why != null) throw new ToolStop(why);
            return new { ok = true };
        }

        /// <summary>The order of the drawing in front (null: not saved from an order), after checking it is the drawing the
        /// page read (its mark). Read only.</summary>
        private static string OrderOfFront(string drawing)
        {
            Document doc;
            try { doc = ToolKit.Doc; } catch (ToolStop) { throw new ToolStop(Proof3DStone.NoDrawing); }
            if (doc == null) throw new ToolStop(Proof3DStone.NoDrawing);
            return ToolKit.Look(d =>
            {
                var p = Proof3DStone.Pick(Proof3DStone.Read(d));
                string now = null;
                try { now = Proof3DStone.DrawingMark(d, p.Stones); } catch { }
                if (p.Refusal != null || string.IsNullOrEmpty(drawing) || now != drawing) throw new ToolStop(Proof3DHost.ChangedSinceShown);
                return SbFaces.OrderOf(d).Order;
            });
        }

        // ------------------------------------------------------------------ Save Picture

        public static async Task<object> SavePictureAsync(JObject args)
        {
            var id = (string)args?["id"];
            if (_saving) { Pieces.Take(id); throw new ToolStop(Busy); }
            int shown = (int?)args?["stones"] ?? 0;
            var client = AddonRuntime.Client;
            bool signedIn = client != null && client.IsConnected;
            string order = null;
            try { if (shown > 0) order = OrderOfFront((string)args?["drawing"]); }
            catch { Pieces.Take(id); throw; }
            var why = Proof3DStone.SaveRefusal(signedIn, order, shown);
            var png = Pieces.Take(id);
            if (why != null) throw new ToolStop(why);
            if (!Proof3DFiles.IsPng(png)) throw new ToolStop(Proof3DFiles.NotWhole);

            _saving = true;
            string tmp = null;
            try
            {
                // the order's pieces and proof version: the order DeepCarve Orders last read, else ask DeepCarve
                var summary = ProofInfoBar.Known(order);
                if (Proof3DFiles.PictureItems(summary).Count == 0)
                {
                    try { summary = await client.GetOrderAsync(order); if (summary != null) ProofInfoBar.Remember(summary); }
                    catch (Exception ex) { Log.Write("3d proof: the order was not read for the picture: " + ex.Message); }
                }
                var items = Proof3DFiles.PictureItems(summary);
                if (items.Count == 0) throw new ToolStop(Proof3DFiles.NoPieces);
                var version = Proof3DFiles.NextVersion(ProofService.SavedVersions(), order, summary.ProofVersion);

                var dir = ToolPaths.Own("Temp\\3D Proof\\Pictures");
                tmp = Path.Combine(dir, ProofService.SafeName(order) + " 3D " + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
                File.WriteAllBytes(tmp, png);
                var ps = new ProofService(ToolKit.App);
                var r = await Proof3DFiles.SavePictureAsync(new Proof3DFiles.PictureSteps
                {
                    Save = () =>
                    {
                        try
                        {
                            ps.CaptureFile(tmp, "proof");
                            return ps.Save(order, items, wholeOrder: true, version: version, notes: "3D proof", send: false, format: "png",
                                           sample: false, order: summary);
                        }
                        catch (InvalidOperationException ex) { throw new ToolStop(ex.Message); }
                    },
                    ProofSubmitted = OrderTimer.ProofSubmitted,
                    Record = p => client.RecordProofAsync(p),
                    Remember = o => ProofInfoBar.Remember(o),
                    Upload = p => ProofUploader.UploadAsync(client, ps, p)
                });
                Log.Write("3d proof: picture saved as proof v" + r.Proof.Version + (r.Upload != null && r.Upload.Ok ? ", uploaded" : ", not uploaded"));
                return new
                {
                    message = Proof3DFiles.SavedWords(r.Proof, r.Upload),
                    uploaded = r.Upload != null && r.Upload.Ok,
                    version = r.Proof.Version,
                    file = Path.GetFileName(r.Proof.FilePath)
                };
            }
            finally
            {
                _saving = false;
                try { if (tmp != null && File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        // ------------------------------------------------------------------ Make AR file

        public static async Task<object> SaveArAsync(JObject args)
        {
            var glb = Pieces.Take((string)args?["glb"]);
            var usdz = Pieces.Take((string)args?["usdz"]);
            int shown = (int?)args?["stones"] ?? 0;
            if (shown <= 0) throw new ToolStop("There is no stone to make an AR file of. Click Load Again first.");
            var order = OrderOfFront((string)args?["drawing"]);
            if (string.IsNullOrWhiteSpace(order)) throw new ToolStop(NoOrderAr);
            if (glb == null || usdz == null) throw new ToolStop(Proof3DFiles.NotWhole);
            if (glb.Length > Proof3DFiles.MaxArBytes || usdz.Length > Proof3DFiles.MaxArBytes)
                throw new ToolStop("The AR file would be too big to send (over 25 MB).");
            var g = Proof3DFiles.CheckGlb(glb);
            var u = Proof3DFiles.CheckUsdz(usdz);
            if (g != null || u != null)
            {
                Log.Write("3d proof: AR file check failed: " + (g != null ? "glb " + g : "") + (u != null ? " usdz " + u : ""));
                throw new ToolStop(Proof3DFiles.ArBad);
            }
            var root = ArtboardService.Root;
            var dir = Proof3DFiles.ArFolder(root, order);
            if (!Proof3DFiles.Inside(root, dir)) throw new ToolStop(NoOrderAr);
            var stem = Proof3DFiles.FreeStem(dir, ProofService.SafeName(order) + " 3D", new[] { ".usdz", ".glb" });
            string fu, fg;
            try
            {
                (fu, fg) = Proof3DFiles.WritePair(dir, stem, usdz, glb);     // never half a pair: a lone .usdz is taken back
            }
            catch (IOException ex)
            {
                Log.Write("3d proof: AR file not written: " + ex.Message);
                throw new ToolStop("The AR files could not be saved in the order's folder (" + ex.Message.TrimEnd('.') + "). Try again.");
            }
            catch (UnauthorizedAccessException)
            {
                throw new ToolStop("Windows does not allow saving in the order's folder: " + dir);
            }
            Log.Write("3d proof: AR files saved: " + Path.GetFileName(fu) + ", " + Path.GetFileName(fg));
            try { Process.Start("explorer.exe", "/select,\"" + fu + "\""); }
            catch (Exception ex) { Log.Write("3d proof: folder not opened: " + ex.Message); }
            var saved = "AR files saved in the order's proofs\\3D folder: " + Path.GetFileName(fu) + " (iPhone, iPad) and " +
                        Path.GetFileName(fg) + " (Android).";
            if (!((bool?)args?["send"] ?? false))
                return new { message = saved + " Attach them to an e-mail or text.", folder = dir };
            Proof3DApproval.Result sent;
            try { sent = await Proof3DApproval.SendAsync(AddonRuntime.Client, order, fg); }
            catch (Exception ex)
            {
                Log.Write("3d proof: the 3D model was not sent: " + ex.Message);
                sent = Proof3DApproval.Words(ProofUploadResult.Fail("error", ex.Message), Proof3DApproval.Slots[0]);
            }
            Log.Write("3d proof: 3D model " + (sent.Ok ? "added to " + sent.Slot : "not added (" + sent.Reason + ")"));
            return new { message = saved + " " + sent.Message, folder = dir, sent = sent.Ok, slot = sent.Slot };
        }
    }
}
