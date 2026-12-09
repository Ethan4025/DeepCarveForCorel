using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Corel.Interop.VGCore;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Proofs
{
    public sealed partial class ProofService
    {
        // ---- the upload to DeepCarve -------------------------------------------------------------

        /// <summary>One proof recorded on this PC; null when it is not in the list.</summary>
        public ProofRecord Find(string proofId)
            => string.IsNullOrEmpty(proofId) ? null : List(null).FirstOrDefault(p => p.ProofId == proofId);

        /// <summary>One plot job recorded on this PC; null when it is not in the list.</summary>
        public PlotRecord FindPlot(string plotId)
            => string.IsNullOrEmpty(plotId) ? null : ListPlots(null).FirstOrDefault(p => p.PlotId == plotId);

        /// <summary>Writes how the upload of a plot file went onto its record and returns the record (null: not in the
        /// list). Same rules as <see cref="RecordUpload"/>; only the record's upload fields change.</summary>
        public PlotRecord RecordPlotUpload(string plotId, bool uploaded, string mediaId, string error,
                                           bool hereOnly = false, string localPath = null)
        {
            return UpdateInStore<PlotRecord>(PlotStorePath, p => p.PlotId == plotId, p =>
            {
                if (uploaded)
                {
                    p.Uploaded = true;
                    p.UploadedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
                    p.MediaId = string.IsNullOrWhiteSpace(mediaId) ? null : mediaId;
                    p.UploadError = null;
                    p.KeptHereOnly = false;
                }
                else if (!p.Uploaded)
                {
                    p.UploadError = string.IsNullOrWhiteSpace(error) ? null : error;
                    p.KeptHereOnly = hereOnly;
                }
                if (!string.IsNullOrEmpty(localPath)) p.LocalPath = localPath;
            });
        }

        /// <summary>Writes how the upload went onto the proof's record and returns the record (null: not in the list).</summary>
        /// <param name="mediaUrl">Where DeepCarve keeps the uploaded picture (uploaded only).</param>
        /// <param name="hereOnly">Not uploaded because DeepCarve refuses the file's format: "Saved here only".</param>
        /// <param name="localPath">The copy in the local documents folder, when one was made now (null: unchanged).</param>
        public ProofRecord RecordUpload(string proofId, bool uploaded, string mediaId, string error,
                                        string mediaUrl = null, bool hereOnly = false, string localPath = null)
        {
            return UpdateInStore<ProofRecord>(StorePath, p => p.ProofId == proofId, p =>
            {
                if (uploaded)
                {
                    p.Uploaded = true;
                    p.UploadedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
                    p.Site = Connection.DeepCarveSession.SiteName;   // round 8 review: the site it went to
                    p.MediaId = string.IsNullOrWhiteSpace(mediaId) ? null : mediaId;
                    p.MediaUrl = string.IsNullOrWhiteSpace(mediaUrl) ? null : mediaUrl;
                    p.UploadError = null;
                    p.KeptHereOnly = false;
                }
                else if (!p.Uploaded)
                {
                    p.UploadError = string.IsNullOrWhiteSpace(error) ? null : error;
                    p.KeptHereOnly = hereOnly;
                }
                if (!string.IsNullOrEmpty(localPath)) p.LocalPath = localPath;
            });
        }

        /// <summary>The highest proof version saved on this PC for each real order (empty when the list cannot be read).
        /// Proofs saved for a sample order are left out: a real order may have the same number.</summary>
        public static Dictionary<string, int> SavedVersions()
        {
            var versions = new Dictionary<string, int>();
            try
            {
                foreach (var p in LoadStrict<ProofRecord>(StorePath))
                {
                    if (p.Sample || string.IsNullOrEmpty(p.OrderId)) continue;
                    versions[p.OrderId] = versions.TryGetValue(p.OrderId, out var v) ? Math.Max(v, p.Version) : p.Version;
                }
            }
            catch (Exception ex) { Log.Write("proof store unreadable: " + ex.Message); }
            return versions;
        }

        /// <summary>The site of a proof saved before the site was kept (round 8 review): the shipped builds talk to
        /// production only since 2026-12-05.</summary>
        internal const string ProductionSite = "deepcarve.online";

        /// <summary>When this program last started a proof upload to each order (UTC, memory only), by site and order.</summary>
        private static readonly Dictionary<string, DateTime> UploadStarts = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The key of an upload start: the DeepCarve site this build talks to and the order number (round 8
        /// review: a beta test build and the shipped build share this PC, so an order number alone may be another site's).</summary>
        private static string StartKey(string orderId, string site) => (site ?? "").Trim().ToLowerInvariant() + "|" + orderId.Trim();

        /// <summary>A proof upload to the order is starting (ProofUploader): counted by <see cref="LastProofUpload"/> at once.
        /// Returns the time kept, for <see cref="ClearProofUploadStart"/>.</summary>
        public static DateTime? NoteProofUploadStart(string orderId)
        {
            if (string.IsNullOrWhiteSpace(orderId)) return null;
            var now = DateTime.UtcNow;
            lock (UploadStarts) UploadStarts[StartKey(orderId, Connection.DeepCarveSession.SiteName)] = now;
            return now;
        }

        /// <summary>The proof upload started at <paramref name="started"/> did not go up (failed or refused): it no longer
        /// counts as this PC's own (round 8 review). A newer start for the same order stays.</summary>
        public static void ClearProofUploadStart(string orderId, DateTime started)
        {
            if (string.IsNullOrWhiteSpace(orderId)) return;
            var key = StartKey(orderId, Connection.DeepCarveSession.SiteName);
            lock (UploadStarts)
                if (UploadStarts.TryGetValue(key, out var kept) && kept <= started) UploadStarts.Remove(key);
        }

        /// <summary>
        /// When this PC (the docker or DeepCarve Files) last uploaded a proof into the order's Design Proof, in UTC; null when
        /// it never did, or the list cannot be read. Proofs saved for a sample order are left out. Read only (round 8, batch
        /// st: a status change this PC's own proof upload caused is not told as "Changed in DeepCarve", Connection\OrderWatch.cs).
        /// </summary>
        /// <param name="site">The DeepCarve site the order is on (round 8 review): a proof saved with another site is left
        /// out; one saved before the site was kept counts for the production site only.</param>
        public static DateTime? LastProofUpload(string orderId, string site)
        {
            if (string.IsNullOrWhiteSpace(orderId)) return null;
            DateTime? last = null;
            // a proof upload this program started (round 8 review: DeepCarve may move the order before the upload is
            // written to the list, which happens only once it has finished)
            lock (UploadStarts) { if (UploadStarts.TryGetValue(StartKey(orderId, site), out var started)) last = started; }
            try
            {
                foreach (var p in LoadStrict<ProofRecord>(StorePath))
                {
                    if (p.Sample || !p.Uploaded || string.IsNullOrEmpty(p.UploadedAt)) continue;
                    if (!string.Equals((p.OrderId ?? "").Trim(), orderId.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.Equals((p.Site ?? ProductionSite).Trim(), (site ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    // UploadedAt is local time ("yyyy-MM-ddTHH:mm:ss")
                    if (!DateTime.TryParse(p.UploadedAt, System.Globalization.CultureInfo.InvariantCulture,
                                           System.Globalization.DateTimeStyles.AssumeLocal, out var at)) continue;
                    var utc = at.ToUniversalTime();
                    if (last == null || utc > last.Value) last = utc;
                }
            }
            catch (Exception ex) { Log.Write("proof store unreadable: " + ex.Message); }
            return last;
        }

        /// <summary>Plot jobs recorded on this PC, newest first; all orders when orderId is empty.</summary>
        public List<PlotRecord> ListPlots(string orderId)
        {
            List<PlotRecord> all;
            try { all = LoadStrict<PlotRecord>(PlotStorePath); }
            catch (Exception ex) { Log.Write("plot store unreadable: " + ex.Message); all = new List<PlotRecord>(); }
            return all
                .Where(p => string.IsNullOrEmpty(orderId) || p.OrderId == orderId)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();
        }

        /// <summary>The saved file of a proof or plot job this PC recorded, with the order it belongs to.
        /// Only files the add-on wrote itself can be placed or shown.</summary>
        public void FindFile(string kind, string id, out string orderId, out string filePath)
        {
            orderId = null; filePath = null;
            if (string.IsNullOrEmpty(id)) throw new InvalidOperationException("No file was given.");
            if (kind == "picture")                     // a ceramic or etching picture (Proofs\PictureService.cs)
            {
                filePath = PictureService.Default.FileOf(id, out orderId);
                return;
            }
            if (kind == "plot")
            {
                var p = ListPlots(null).FirstOrDefault(x => x.PlotId == id);
                if (p != null) { orderId = p.OrderId; filePath = p.FilePath; }
            }
            else
            {
                var p = List(null).FirstOrDefault(x => x.ProofId == id);
                if (p != null) { orderId = p.OrderId; filePath = p.FilePath; }
            }
            if (filePath == null) throw new InvalidOperationException("That file is not in the saved list on this PC.");
            if (!File.Exists(filePath)) throw new InvalidOperationException("The file is no longer on this PC: " + filePath);
        }

        /// <summary>Proofs recorded on this PC, newest first; all orders when orderId is empty.</summary>
        public List<ProofRecord> List(string orderId)
        {
            List<ProofRecord> all;
            try { all = LoadStrict<ProofRecord>(StorePath); }
            catch (Exception ex) { Log.Write("proof store unreadable: " + ex.Message); all = new List<ProofRecord>(); }
            return all
                .Where(p => string.IsNullOrEmpty(orderId) || p.OrderId == orderId)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();
        }

        // ---- proof list on disk ----------------------------------------------------

        /// <summary>Missing file = empty list; an unreadable or damaged file throws (it is never treated as empty).</summary>
        private static List<T> LoadStrict<T>(string path)
        {
            if (!File.Exists(path)) return new List<T>();
            return JsonConvert.DeserializeObject<List<T>>(File.ReadAllText(path)) ?? new List<T>();
        }

        /// <summary>Adds one record: one writer at a time across CorelDRAW windows, written through a temp file.</summary>
        private static void AppendToStore<T>(string path, T rec)
        {
            using (var gate = new Mutex(false, StoreMutexName))
            {
                bool held = false;
                try
                {
                    try { held = gate.WaitOne(TimeSpan.FromSeconds(5)); }
                    catch (AbandonedMutexException) { held = true; }
                    if (!held) throw new InvalidOperationException("The saved-jobs list is in use by another CorelDRAW window. Try again.");

                    List<T> all;
                    try { all = LoadStrict<T>(path); }
                    catch (JsonException ex)
                    {
                        // Keep the damaged list for recovery instead of overwriting it.
                        var keep = path + ".damaged-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                        File.Copy(path, keep, true);
                        Log.Write("store damaged, kept as " + keep + ": " + ex.Message);
                        all = new List<T>();
                    }
                    catch (IOException ex)
                    {
                        throw new InvalidOperationException("The file was saved, but the saved-jobs list could not be read (" + ex.Message + "). Try again.");
                    }

                    all.Add(rec);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var tmp = path + ".tmp";
                    File.WriteAllText(tmp, JsonConvert.SerializeObject(all, Formatting.Indented));
                    if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
                    else File.Move(tmp, path);
                }
                finally { if (held) gate.ReleaseMutex(); }
            }
        }

        /// <summary>
        /// Changes one record of the list in place (same gate and temp-file write as AppendToStore).
        /// A list that cannot be read is left exactly as it is: the error goes to the caller.
        /// </summary>
        private static T UpdateInStore<T>(string path, Func<T, bool> match, Action<T> change) where T : class
        {
            using (var gate = new Mutex(false, StoreMutexName))
            {
                bool held = false;
                try
                {
                    try { held = gate.WaitOne(TimeSpan.FromSeconds(5)); }
                    catch (AbandonedMutexException) { held = true; }
                    if (!held) throw new InvalidOperationException("The saved-jobs list is in use by another CorelDRAW window. Try again.");

                    var all = LoadStrict<T>(path);
                    var rec = all.FirstOrDefault(match);
                    if (rec == null) return null;
                    change(rec);
                    var tmp = path + ".tmp";
                    File.WriteAllText(tmp, JsonConvert.SerializeObject(all, Formatting.Indented));
                    File.Replace(tmp, path, path + ".bak");
                    return rec;
                }
                finally { if (held) gate.ReleaseMutex(); }
            }
        }
    }
}
