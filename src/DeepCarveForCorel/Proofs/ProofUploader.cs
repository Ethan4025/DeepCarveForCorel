using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;

namespace DeepCarve.Corel.Proofs
{
    /// <summary>A saved proof after an upload was tried, and what to tell the user.</summary>
    public sealed class ProofUploadOutcome
    {
        public ProofRecord Proof { get; set; }
        public bool Ok { get; set; }
        public string Message { get; set; }
        /// <summary>Not uploaded because DeepCarve does not take the file: the proof is "Saved here only",
        /// kept in the local documents folder (LocalPath of the proof).</summary>
        public bool HereOnly { get; set; }
    }

    /// <summary>A saved plot file after an upload was tried, and what to tell the user.</summary>
    public sealed class PlotUploadOutcome
    {
        public PlotRecord Plot { get; set; }
        public bool Ok { get; set; }
        public string Message { get; set; }
        /// <summary>Not uploaded because DeepCarve does not take the file: "Saved here only" (see <see cref="ProofUploadOutcome.HereOnly"/>).</summary>
        public bool HereOnly { get; set; }
    }

    /// <summary>What the upload routine (<see cref="ProofUploader"/>) reads and writes on a proof or plot record.
    /// Implemented explicitly where the names differ, so proofs.json and plots.json are written exactly as before.</summary>
    internal interface IUploadRecord
    {
        string Id { get; }
        string OrderId { get; }
        string FilePath { get; }
        bool Sample { get; }
        bool Uploaded { get; set; }
        string UploadedAt { get; set; }
        string MediaId { get; set; }
        /// <summary>Proofs only; a plot record has none and ignores it.</summary>
        string MediaUrl { get; set; }
        string UploadError { get; set; }
        bool KeptHereOnly { get; set; }
        string LocalPath { get; set; }
    }

    /// <summary>
    /// Uploads a proof or plot file that is already saved on this PC into the order's Documents in DeepCarve (a proof into
    /// "Design Proof", a plot file into "Cut File": Connection\OrderDocuments.cs) and writes the outcome onto its record.
    /// Used by the docker and by DeepCarve Files, after a save and for "Upload" on a saved file. It never throws and never
    /// touches the saved file: a failed upload leaves the file saved.
    ///
    /// The saved file itself goes up (a PDF proof as the PDF). An SVG goes up as a clean copy made for the upload only
    /// (no scripts, pictures or outside links, which DeepCarve refuses); the saved SVG is not changed.
    /// </summary>
    public static class ProofUploader
    {
        public const string NotSignedIn = "Not signed in to DeepCarve.";
        /// <summary>Said when an SVG's pictures were left out of the clean copy that went up.</summary>
        public const string PicturesLeftOut = "Pictures in the SVG were left out of the upload; the full file is kept on this PC.";

        private static readonly HashSet<string> InFlight = new HashSet<string>();      // files being uploaded, by "proof:"/"plot:" + id

        private static bool Claim(string key) { lock (InFlight) return InFlight.Add(key); }
        private static void Release(string key) { lock (InFlight) InFlight.Remove(key); }

        // ---- proofs -----------------------------------------------------------------------------------

        private static readonly Kind<ProofRecord> Proofs = new Kind<ProofRecord>
        {
            Key = "proof", Noun = "proof", Slot = OrderDocuments.DesignProof,
            Find = (svc, id) => svc.Find(id),
            Record = (svc, rec, r, hereOnly, keptAt) => svc.RecordUpload(rec.ProofId, r.Ok, r.MediaId, r.Ok ? null : r.Message,
                                                                         r.MediaUrl, hereOnly, keptAt),
            LocalCopy = LocalFiles.Find, LocalFolder = LocalFiles.FolderOf,
        };

        public static async Task<ProofUploadOutcome> UploadAsync(IDeepCarveClient client, ProofService proofs, ProofRecord proof)
        {
            var o = await UploadOneAsync(Proofs, client, proofs, proof);
            return new ProofUploadOutcome { Proof = o.Record, Ok = o.Ok, Message = o.Message, HereOnly = o.HereOnly };
        }

        // ---- plot files -------------------------------------------------------------------------------

        private static readonly Kind<PlotRecord> Plots = new Kind<PlotRecord>
        {
            Key = "plot", Noun = "plot file", Slot = OrderDocuments.CutFile,
            Find = (svc, id) => svc.FindPlot(id),
            Record = (svc, rec, r, hereOnly, keptAt) => svc.RecordPlotUpload(rec.PlotId, r.Ok, r.MediaId, r.Ok ? null : r.Message, hereOnly, keptAt),
            LocalCopy = LocalFiles.Find, LocalFolder = LocalFiles.FolderOf,
        };

        public static async Task<PlotUploadOutcome> UploadPlotAsync(IDeepCarveClient client, ProofService proofs, PlotRecord plot)
        {
            var o = await UploadOneAsync(Plots, client, proofs, plot);
            return new PlotUploadOutcome { Plot = o.Record, Ok = o.Ok, Message = o.Message, HereOnly = o.HereOnly };
        }

        // ---- one routine for both ----------------------------------------------------------------------
        // Pictures (PictureService.UploadAsync) keep their own routine: there every refusal is "Saved here only", a
        // missing file is written on the record, a timeout is noted and an outcome that could not be noted is said.

        /// <summary>What differs between a proof and a plot file: the words, the slot and the store calls.</summary>
        private sealed class Kind<T> where T : class, IUploadRecord
        {
            public string Key;             // "proof" | "plot": the claim key and the log prefix
            public string Noun;            // "proof" | "plot file": the words for the user
            public string Slot;            // the slot in the order's documents
            public Func<ProofService, string, T> Find;
            public Func<ProofService, T, ProofUploadResult, bool, string, T> Record;     // (store, record, result, hereOnly, keptAt)
            public Func<T, string> LocalCopy;
            public Func<T, string> LocalFolder;
        }

        private struct Outcome<T> { public T Record; public bool Ok; public string Message; public bool HereOnly; }

        private static async Task<Outcome<T>> UploadOneAsync<T>(Kind<T> kind, IDeepCarveClient client, ProofService store, T rec)
            where T : class, IUploadRecord
        {
            if (rec == null) return new Outcome<T> { Ok = false, Message = "That " + kind.Noun + " is not in the saved list on this PC." };
            if (rec.Uploaded) return new Outcome<T> { Record = rec, Ok = true, Message = "Already uploaded to DeepCarve." };

            // One upload of a file at a time in this program: the page may ask twice (the upload after a
            // save is still running when Upload is pressed on the saved file).
            string claim = kind.Key + ":" + (rec.Id ?? rec.FilePath ?? "");
            if (!Claim(claim)) return new Outcome<T> { Record = rec, Ok = false, Message = "This " + kind.Noun + " is already being uploaded." };
            try { return await UploadClaimedAsync(kind, client, store, rec); }
            finally { Release(claim); }
        }

        private static async Task<Outcome<T>> UploadClaimedAsync<T>(Kind<T> kind, IDeepCarveClient client, ProofService store, T rec)
            where T : class, IUploadRecord
        {
            ProofUploadResult result = null;
            string note = null;
            DateTime? started = null;
            try
            {
                if (!client.IsConnected) result = ProofUploadResult.Fail("notSignedIn", NotSignedIn);
                // a real order may have the number of a sample order: a sample file never goes to it
                else if (rec.Sample) result = ProofUploadResult.Fail("sample", "This " + kind.Noun + " was saved for a sample order. It cannot be uploaded to DeepCarve.");
                else
                {
                    var now = kind.Find(store, rec.Id);            // the other program (docker / DeepCarve Files) may have uploaded it meanwhile
                    if (now != null && now.Uploaded)
                        return new Outcome<T> { Record = now, Ok = true, Message = "Already uploaded to DeepCarve." };
                    // a status move this upload causes is this PC's doing (Connection\OrderWatch.cs), even while it runs
                    if (kind.Slot == OrderDocuments.DesignProof) started = ProofService.NoteProofUploadStart(rec.OrderId);
                    var sent = await SendAsync(client, rec.OrderId, kind.Slot, rec.FilePath);
                    result = sent.Item1; note = sent.Item2;
                }
            }
            catch (Exception ex)
            {
                Log.Write(kind.Key + " upload: failed: " + ex.GetType().Name + ": " + ex.Message);
                result = ProofUploadResult.Fail("error", "The " + kind.Noun + " could not be uploaded (" + ex.Message.TrimEnd('.') + ").");
            }
            // round 8 review: an upload that did not go up is no longer this PC's own doing (a later status move is told)
            if (started != null && !result.Ok) ProofService.ClearProofUploadStart(rec.OrderId, started.Value);

            // "Not signed in" is not a fault of this file, and a sample file is marked already: neither is written onto the record.
            bool keepReason = !result.Ok && result.Reason != "notSignedIn" && result.Reason != "sample";
            // DeepCarve does not take this file: it stays in the local documents folder, said plainly
            bool hereOnly = !result.Ok && result.Reason == "format";
            string keptAt = null;
            if (hereOnly)
            {
                keptAt = kind.LocalCopy(rec);
                if (keptAt == null)
                {
                    keptAt = LocalFiles.Keep(rec.FilePath, kind.LocalFolder(rec), out var keepProblem);
                    if (keptAt == null) Log.Write(kind.Key + " upload: no copy in the local documents folder: " + keepProblem);
                }
                result.Message = KeptHere(result.Message, keptAt, rec.FilePath);
            }
            if (result.Ok || keepReason)
            {
                T saved = null;
                try
                {
                    saved = kind.Record(store, rec, result, hereOnly, keptAt);
                    if (saved == null) Log.Write(kind.Key + " upload: the " + kind.Noun + " is no longer in the saved list; the outcome is not recorded");
                }
                catch (Exception ex) { Log.Write(kind.Key + " upload: the outcome could not be recorded: " + ex.Message); }
                if (saved != null) rec = saved;
                else
                {
                    // not written to the list on disk: the page still gets the true outcome
                    if (result.Ok) { rec.Uploaded = true; rec.UploadedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"); rec.MediaId = result.MediaId; rec.MediaUrl = result.MediaUrl; rec.UploadError = null; rec.KeptHereOnly = false; }
                    else if (!rec.Uploaded) { rec.UploadError = result.Message; rec.KeptHereOnly = hereOnly; }
                    if (keptAt != null) rec.LocalPath = keptAt;
                }
            }
            Log.Write(kind.Key + " upload: " + (result.Ok ? "uploaded " : "not uploaded (" + result.Reason + ") ") + Path.GetFileName(rec.FilePath ?? ""));
            return new Outcome<T> { Record = rec, Ok = result.Ok, Message = Said(result, kind.Slot, note), HereOnly = hereOnly };
        }

        // ---- shared ------------------------------------------------------------------------------------

        /// <summary>
        /// Sends the saved file (an SVG as its clean copy, see <see cref="OrderDocuments.CleanSvgCopy"/>) into the slot,
        /// under the saved file's own name. Returns the result and a note for the user (null when there is none).
        /// </summary>
        private static async Task<Tuple<ProofUploadResult, string>> SendAsync(IDeepCarveClient client, string orderId, string slot, string file)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file))
                return Tuple.Create(ProofUploadResult.Fail("noFile", "The file is no longer on this PC."), (string)null);
            string upload = file, note = null;
            OrderDocuments.SvgCopy copy = null;
            if (ProofService.FormatOf(file) == "svg")
            {
                copy = OrderDocuments.CleanSvgCopy(file);
                if (copy.Path != null)
                {
                    upload = copy.Path;
                    Log.Write("upload: a clean copy of the SVG goes up (" + string.Join(", ", copy.Removed.Select(k => k.Key + " " + k.Value)) + " left out)");
                    if (copy.PicturesLeftOut > 0) note = PicturesLeftOut;
                }
            }
            try
            {
                var result = await client.UploadOrderDocumentAsync(orderId, slot, upload, Path.GetFileName(file));
                return Tuple.Create(result ?? ProofUploadResult.Fail("error", "DeepCarve gave no answer."), note);
            }
            finally { if (copy?.Folder != null) OrderDocuments.DeleteFolder(copy.Folder); }
        }

        /// <summary>"Saved here only": where the file is kept on this PC, added to the message.</summary>
        private static string KeptHere(string message, string keptAt, string filePath)
        {
            var where = keptAt != null ? Path.GetDirectoryName(keptAt) : Path.GetDirectoryName(filePath ?? "");
            return (message ?? "").TrimEnd() + " The file is kept on this PC in " + where + ".";
        }

        /// <summary>What the page says: "Uploaded to DeepCarve (Design Proof)." or the reason, with the note.</summary>
        private static string Said(ProofUploadResult result, string slot, string note)
        {
            var text = result.Ok ? "Uploaded to DeepCarve (" + slot + ")." : result.Message;
            // the note is about what went up: said only when the upload worked
            return note == null || !result.Ok ? text : (text ?? "").TrimEnd() + " " + note;
        }
    }
}
