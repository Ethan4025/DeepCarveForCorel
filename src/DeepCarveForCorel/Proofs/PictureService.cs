using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proofs
{
    /// <summary>One place in the order's Documents in DeepCarve that a ceramic or etching picture goes into.</summary>
    public sealed class PictureSlot
    {
        public PictureSlot(string use, string kind, int slotId, string slotName, string what = null, params string[] moreFormats)
        {
            Use = use; Kind = kind; SlotId = slotId; SlotName = slotName; What = what ?? "";
            MoreFormats = moreFormats ?? new string[0];
        }
        /// <summary>Ceramic or Etching.</summary>
        public string Use { get; }
        /// <summary>Production, Proof or Original.</summary>
        public string Kind { get; }
        /// <summary>The slot's id ("typeId") in the order's Documents on deepcarve.online.</summary>
        public int SlotId { get; }
        /// <summary>The slot's name as the site shows it.</summary>
        public string SlotName { get; }
        /// <summary>What goes there, in the shop's words (owner, 2026-12-08), shown where the picture is asked about.</summary>
        public string What { get; }
        /// <summary>File kinds this slot takes besides pictures (lower case, no dot): the ceramic print file is a PDF.</summary>
        public IReadOnlyList<string> MoreFormats { get; }
    }

    /// <summary>
    /// Ceramic and etching pictures (owner's request, docs\Later.md item 5): a photo or other picture brought into an
    /// order (dropped, pasted or added with Add picture, in the CorelDRAW docker and in DeepCarve Files) is asked about:
    /// Ceramic or Etching, then Production, Proof or Original. <see cref="Table"/> is the one place that says which
    /// slot of the order's Documents each answer goes into. "Other / just save it" has no slot: the picture is only saved.
    /// </summary>
    public static class PictureSlots
    {
        public const string Ceramic = "Ceramic", Etching = "Etching", Other = "Other";
        public const string Production = "Production", Proof = "Proof", Original = "Original";

        /// <summary>
        /// THE mapping (slot ids seen on deepcarve.online, docs\DeepCarve_API_Map.md and docs\Later.md item 5).
        /// Original Photo (166) is in the Customer Documents group; its name is still to be checked with the owner.
        /// What each slot gets (owner, 2026-12-08, docs\OwnerAnswers-2026-12-07.md answer 2):
        ///   Ceramic: the photo -> Original Photo; the print file (the cropped photo masked by a vector shape) as a PDF ->
        ///   Production Ceramic; a light PNG of it -> Ceramic Design. Make ceramic files (Proofs\PictureMake.cs) writes both.
        ///   Etching: the color picture -> Original Photo; the design copy, a black-and-white 1-bit BMP (Make etching BMP)
        ///   -> Etching (the etching proof); the processed copy from PhotoGrave -> Production Etching.
        /// Etching proof (owner, 2026-12-09, answer 1 "b"): the black-and-white picture the add-on makes itself from the photo
        /// (Make etching BMP) is the one that goes in the Etching proof slot. A PhotoGrave proof can still be put there by
        /// hand (+ Add picture: Etching, Proof), the same as any picture.
        /// The ids and names are the same as before, so pictures saved earlier read and upload as they did.
        /// </summary>
        public static readonly IReadOnlyList<PictureSlot> Table = new[]
        {
            new PictureSlot(Ceramic, Production, 186, "Production Ceramic", "The print file: the cropped photo in its shape, as a PDF (Make ceramic files).", "pdf"),
            new PictureSlot(Ceramic, Proof,      194, "Ceramic Design",     "A light PNG of the print file, for the customer (Make ceramic files)."),
            new PictureSlot(Ceramic, Original,   166, "Original Photo",     "The customer's photo, as it came."),
            new PictureSlot(Etching, Production, 185, "Production Etching", "The processed copy from PhotoGrave."),
            new PictureSlot(Etching, Proof,      167, "Etching",            "The design copy: the black-and-white BMP the add-on makes from the photo (Make etching BMP). A PhotoGrave proof can be added by hand."),
            new PictureSlot(Etching, Original,   166, "Original Photo",     "The color picture, as it came."),
        };

        /// <summary>The picture files that are asked about (lower case, no dot). The site's upload box may not take all of them yet.</summary>
        public static readonly IReadOnlyList<string> Formats = new[] { "jpg", "jpeg", "png", "tif", "tiff", "bmp", "gif", "webp", "heic" };

        /// <summary>The slot for an answer (case does not matter); null for Other or an answer not in the table.</summary>
        public static PictureSlot Find(string use, string kind)
            => Table.FirstOrDefault(s => string.Equals(s.Use, (use ?? "").Trim(), StringComparison.OrdinalIgnoreCase)
                                      && string.Equals(s.Kind, (kind ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

        public static bool IsOther(string use) => string.Equals((use ?? "").Trim(), Other, StringComparison.OrdinalIgnoreCase);

        /// <summary>True for a photo or other picture file (by its extension).</summary>
        public static bool IsPicture(string path)
        {
            var ext = (Path.GetExtension(path ?? "") ?? "").TrimStart('.').ToLowerInvariant();
            return ext.Length > 0 && Formats.Contains(ext);
        }

        /// <summary>True when <paramref name="path"/> may be saved into <paramref name="slot"/>: a picture, or one of the
        /// slot's own other file kinds (a PDF for the ceramic print file). Without a slot (Other): pictures only.</summary>
        public static bool Accepts(PictureSlot slot, string path)
        {
            if (IsPicture(path)) return true;
            var ext = (Path.GetExtension(path ?? "") ?? "").TrimStart('.').ToLowerInvariant();
            return slot != null && ext.Length > 0 && slot.MoreFormats.Contains(ext);
        }

        /// <summary>"JPG, PNG, TIF, BMP, GIF, WebP or HEIC", for messages.</summary>
        public static string FormatWords => "JPG, PNG, TIF, BMP, GIF, WebP or HEIC";
    }

    /// <summary>One ceramic or etching picture (or another picture, "Other") saved for an order on this PC.</summary>
    public sealed class PictureRecord
    {
        public string PictureId { get; set; }
        public string OrderId { get; set; }
        public string Use { get; set; }                // Ceramic | Etching | Other
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string Kind { get; set; }        // Production | Proof | Original (none for Other)
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public int? SlotId { get; set; }        // the Documents slot (none for Other: only saved)
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string SlotName { get; set; }
        public string Format { get; set; }             // jpg | png | tif | ...
        public string FilePath { get; set; }           // the copy in the order's folder (pictures\)
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string OriginalName { get; set; }
        public string CreatedAt { get; set; }          // ISO 8601, local time
        public bool Uploaded { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string UploadedAt { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string UploadError { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string MediaId { get; set; }
        /// <summary>The copy in the local documents folder (Proofs\LocalFiles.cs).</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string LocalPath { get; set; }
        /// <summary>True while DeepCarve did not take the picture (refused it, or the upload failed): "Saved here only", with Upload.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool KeptHereOnly { get; set; }
        /// <summary>The last upload took too long and was stopped: DeepCarve may already have the picture, so the page asks
        /// before uploading it again (no picture twice in the order's documents).</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool UploadTimedOut { get; set; }
        /// <summary>Saved for a built-in SAMPLE order (signed out): never uploaded.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Sample { get; set; }
    }

    /// <summary>A file Make ceramic files or Make etching BMP wrote (a temp file in its own folder under
    /// <see cref="PictureService.PasteRoot"/>), and the slot it is for.</summary>
    public sealed class MadePicture
    {
        public MadePicture(string use, string kind, string file) { Use = use; Kind = kind; File = file; }
        public string Use { get; }
        public string Kind { get; }
        public string File { get; }
    }

    /// <summary>A saved picture after an upload was tried, and what to tell the user.</summary>
    public sealed class PictureUploadOutcome
    {
        public PictureRecord Picture { get; set; }
        public bool Ok { get; set; }
        public string Message { get; set; }
        /// <summary>DeepCarve did not take the picture: "Saved here only" (kept in the order's folder and the local documents folder).</summary>
        public bool HereOnly { get; set; }
        /// <summary>The upload took too long and was stopped: DeepCarve may already have the picture.</summary>
        public bool TimedOut { get; set; }
    }

    /// <summary>
    /// Saves ceramic and etching pictures for an order and uploads them into the order's Documents in DeepCarve
    /// (<see cref="PictureSlots.Table"/>). A picture is copied into the order's folder as
    /// "&lt;order&gt; Ceramic Proof.jpg" (" (2)", " (3)" ... when that name is taken: a file is never replaced), with a second
    /// copy in the local documents folder (&lt;folder&gt;\&lt;order&gt;\Whole order), and listed in
    /// %LOCALAPPDATA%\DeepCarveForCorel\pictures\pictures.json. The upload comes after the save and never undoes it.
    /// Unlike proofs and plot files, every refusal or failure of the upload (not only a refused format) keeps the
    /// picture as "Saved here only" with an Upload button; only "not signed in" and sample orders do not.
    /// All folders are given to the constructor, so the self-test (PictureSelfTest) works in %TEMP% only.
    /// </summary>
    public sealed class PictureService
    {
        private const string StoreMutexName = "DeepCarveForCorel.PictureStore";
        private const int PreviewMaxPixels = 480;
        private readonly string _storeDir;
        private readonly Func<string> _ordersRoot;
        private readonly Func<string> _localFolder;
        private readonly Action<string> _log;
        private readonly string _mutexName;

        private static readonly HashSet<string> InFlight = new HashSet<string>();      // pictures being uploaded, by id

        /// <param name="mutexName">The self-test gives its own, so it never waits on (or for) the real list's writers.</param>
        public PictureService(string storeDir, Func<string> ordersRoot, Func<string> localFolder, Action<string> log = null, string mutexName = null)
        {
            _storeDir = storeDir ?? throw new ArgumentNullException(nameof(storeDir));
            _ordersRoot = ordersRoot ?? throw new ArgumentNullException(nameof(ordersRoot));
            _localFolder = localFolder ?? throw new ArgumentNullException(nameof(localFolder));
            _log = log ?? (_ => { });
            _mutexName = string.IsNullOrEmpty(mutexName) ? StoreMutexName : mutexName;
        }

        /// <summary>The real folders: the list in %LOCALAPPDATA%, the DeepCarve orders folder and the local documents folder.</summary>
        public static readonly PictureService Default = new PictureService(DefaultStoreDir, () => Artboards.ArtboardService.Root,
                                                                          () => LocalFiles.Folder, Log.Write);

        public static string DefaultStoreDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "pictures");

        public string StorePath => Path.Combine(_storeDir, "pictures.json");

        // ---- names ---------------------------------------------------------------------------------------

        /// <summary>The file name without extension: "&lt;order&gt; Ceramic Proof"; for Other the picture's own name with the
        /// order in front ("&lt;order&gt; Picture" for a pasted picture with no name of its own).</summary>
        public static string StemFor(string orderId, string use, string kind, string originalStem)
        {
            var safe = ProofService.SafeName((orderId ?? "").Trim());
            var slot = PictureSlots.Find(use, kind);
            if (slot != null) return safe + " " + slot.Use + " " + slot.Kind;
            var own = Clean(originalStem);
            var generic = own.Length == 0 || new[] { "image", "picture", "pasted picture", "clipboard", "screenshot" }
                .Any(g => string.Equals(own, g, StringComparison.OrdinalIgnoreCase));
            if (generic) return safe + " Picture";
            return own.StartsWith(safe, StringComparison.OrdinalIgnoreCase) ? own : safe + " " + own;
        }

        /// <summary>".jpg", ".png", ".tif" ... (lower case; .jpeg is saved as .jpg).</summary>
        public static string ExtensionOf(string path)
        {
            var ext = (Path.GetExtension(path ?? "") ?? "").ToLowerInvariant();
            return ext == ".jpeg" ? ".jpg" : ext;
        }

        private static string Clean(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string((name ?? "").Select(c => Array.IndexOf(bad, c) >= 0 || c < ' ' ? '_' : c).ToArray()).Trim().Trim('.').Trim();
            return s.Length > 80 ? s.Substring(0, 80).Trim() : s;
        }

        /// <summary>Copies <paramref name="source"/> to dir\stem.ext, or dir\stem (2).ext, (3) ... when that name is taken.
        /// Written through a temp file; an existing file is never replaced.</summary>
        public static string CopyNew(string source, string dir, string stem, string ext)
        {
            Directory.CreateDirectory(dir);
            var tmp = Path.Combine(dir, stem + ".tmp-" + Guid.NewGuid().ToString("N") + ext);
            try
            {
                File.Copy(source, tmp, false);
                if (new FileInfo(tmp).Length == 0) throw new InvalidOperationException("The picture could not be copied.");
                File.SetAttributes(tmp, File.GetAttributes(tmp) & ~FileAttributes.ReadOnly);
                for (int n = 1; n <= 500; n++)
                {
                    var dest = Path.Combine(dir, n == 1 ? stem + ext : stem + " (" + n + ")" + ext);
                    if (File.Exists(dest)) continue;
                    try { File.Move(tmp, dest); return dest; }
                    catch (IOException) when (File.Exists(dest)) { /* taken meanwhile: the next number */ }
                }
                throw new InvalidOperationException("There are too many pictures named " + stem + " in " + dir + ".");
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best effort */ } }
        }

        /// <summary>The order's folder for pictures: &lt;orders folder&gt;\&lt;order&gt;\pictures.</summary>
        public string OrderPictureFolder(string orderId) => Path.Combine(_ordersRoot(), ProofService.SafeName(orderId ?? ""), "pictures");

        /// <summary>The picture's folder in the local documents folder: &lt;folder&gt;\&lt;order&gt;\Whole order.</summary>
        public string LocalFolderOf(string orderId)
            => Path.Combine(_localFolder(), ProofService.SafeName(orderId ?? "No order"), LocalFiles.PieceFolderName(null, true));

        // ---- save ----------------------------------------------------------------------------------------

        /// <summary>Saves a picture for an order (see the class). <paramref name="originalName"/>: the name the picture had
        /// (a pasted picture: the name the page gave it); default: the source's own name.</summary>
        public PictureRecord Save(string orderId, string use, string kind, string source, bool sample, string originalName = null)
        {
            if (string.IsNullOrWhiteSpace(orderId)) throw new InvalidOperationException("No order was given for this picture.");
            orderId = orderId.Trim();
            var slot = PictureSlots.Find(use, kind);
            bool other = PictureSlots.IsOther(use);
            if (slot == null && !other) throw new InvalidOperationException("Choose Ceramic or Etching, then Production, Proof or Original.");
            if (string.IsNullOrWhiteSpace(source) || !File.Exists(source))
                throw new InvalidOperationException("The picture is no longer there" + (string.IsNullOrWhiteSpace(source) ? "." : ": " + source));
            if (!PictureSlots.Accepts(slot, source))
                throw new InvalidOperationException(Path.GetFileName(source) + " is not a picture. Pictures are " + PictureSlots.FormatWords + " files" +
                    (slot != null && slot.MoreFormats.Count > 0
                        ? " (" + slot.SlotName + " also takes " + string.Join(", ", slot.MoreFormats.Select(f => f.ToUpperInvariant())) + ")." : "."));
            var info = new FileInfo(source);
            if (info.Length == 0) throw new InvalidOperationException(info.Name + " is empty (0 bytes).");

            var own = string.IsNullOrWhiteSpace(originalName) ? info.Name : Path.GetFileName(originalName.Trim());
            var ext = ExtensionOf(source);
            var stem = StemFor(orderId, use, kind, Path.GetFileNameWithoutExtension(own));
            var file = CopyNew(source, OrderPictureFolder(orderId), stem, ext);
            var rec = new PictureRecord
            {
                PictureId = Guid.NewGuid().ToString("N"),
                OrderId = orderId,
                Use = slot != null ? slot.Use : PictureSlots.Other,
                Kind = slot?.Kind,
                SlotId = slot?.SlotId,
                SlotName = slot?.SlotName,
                Format = ext.TrimStart('.'),
                FilePath = file,
                OriginalName = own,
                CreatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                Uploaded = false,
                Sample = sample
            };
            // the second copy, in the local documents folder; a failed copy never stops the save
            rec.LocalPath = LocalFiles.Keep(file, LocalFolderOf(orderId), out var keepProblem);
            if (rec.LocalPath == null) _log("picture: no copy in the local documents folder: " + keepProblem);
            Append(rec);
            _log("picture saved (" + rec.Use + (rec.Kind == null ? "" : " " + rec.Kind) + "): " + file);
            return rec;
        }

        // ---- the list ------------------------------------------------------------------------------------

        /// <summary>Pictures saved on this PC, newest first; all orders when orderId is empty.</summary>
        public List<PictureRecord> List(string orderId)
        {
            List<PictureRecord> all;
            try { all = Load(); }
            catch (Exception ex) { _log("picture list unreadable: " + ex.Message); all = new List<PictureRecord>(); }
            return all.Where(p => string.IsNullOrEmpty(orderId) || p.OrderId == orderId)
                      .OrderByDescending(p => p.CreatedAt, StringComparer.Ordinal)
                      .ToList();
        }

        public PictureRecord Find(string pictureId)
            => string.IsNullOrEmpty(pictureId) ? null : List(null).FirstOrDefault(p => p.PictureId == pictureId);

        /// <summary>Writes how the upload went onto the record and returns it (null: not in the list).</summary>
        public PictureRecord RecordUpload(string pictureId, bool uploaded, string mediaId, string error, bool hereOnly, string localPath = null,
                                          bool timedOut = false)
        {
            return Update(p => p.PictureId == pictureId, p =>
            {
                if (uploaded)
                {
                    p.Uploaded = true;
                    p.UploadedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
                    p.MediaId = string.IsNullOrWhiteSpace(mediaId) ? null : mediaId;
                    p.UploadError = null;
                    p.KeptHereOnly = false;
                    p.UploadTimedOut = false;
                }
                else if (!p.Uploaded)
                {
                    p.UploadError = string.IsNullOrWhiteSpace(error) ? null : error;
                    p.KeptHereOnly = hereOnly;
                    p.UploadTimedOut = timedOut;
                }
                if (!string.IsNullOrEmpty(localPath)) p.LocalPath = localPath;
            });
        }

        /// <summary>The real file of a saved picture: the one in the order's folder, else the copy in the local documents
        /// folder. Throws with plain words when there is none.</summary>
        public string FileOf(string pictureId, out string orderId)
        {
            var p = Find(pictureId) ?? throw new InvalidOperationException("That picture is not in the saved list on this PC.");
            orderId = p.OrderId;
            if (!string.IsNullOrEmpty(p.FilePath) && File.Exists(p.FilePath)) return p.FilePath;
            if (!string.IsNullOrEmpty(p.LocalPath) && File.Exists(p.LocalPath)) return p.LocalPath;
            throw new InvalidOperationException("The picture is no longer on this PC: " + p.FilePath);
        }

        private List<PictureRecord> Load()
        {
            var path = StorePath;
            if (!File.Exists(path)) return new List<PictureRecord>();
            return JsonConvert.DeserializeObject<List<PictureRecord>>(File.ReadAllText(path)) ?? new List<PictureRecord>();
        }

        private void Append(PictureRecord rec)
        {
            WithStore(() =>
            {
                List<PictureRecord> all;
                try { all = Load(); }
                catch (JsonException ex)
                {
                    // the damaged list is kept for recovery, never written over
                    var keep = StorePath + ".damaged-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    File.Copy(StorePath, keep, true);
                    _log("picture list damaged, kept as " + keep + ": " + ex.Message);
                    all = new List<PictureRecord>();
                }
                catch (IOException ex)
                {
                    throw new InvalidOperationException("The picture was saved, but the list of saved pictures could not be read (" + ex.Message + "). Try again.");
                }
                all.Add(rec);
                Write(all);
                return rec;
            });
        }

        private PictureRecord Update(Func<PictureRecord, bool> match, Action<PictureRecord> change)
        {
            return WithStore(() =>
            {
                var all = Load();                          // a list that cannot be read is left as it is: the error goes up
                var rec = all.FirstOrDefault(match);
                if (rec == null) return null;
                change(rec);
                Write(all);
                return rec;
            });
        }

        private void Write(List<PictureRecord> all)
        {
            Directory.CreateDirectory(_storeDir);
            var path = StorePath;
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(all, Formatting.Indented));
            // a virus scanner or the search indexer can hold the list for a moment: tried again a few times before giving up
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
                    else File.Move(tmp, path);
                    if (attempt > 1) _log("pictures: the list was saved on try " + attempt);
                    return;
                }
                catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && attempt < 5)
                {
                    Thread.Sleep(50 * attempt * attempt);
                }
            }
        }

        /// <summary>One writer at a time, across the CorelDRAW dockers and DeepCarve Files.</summary>
        private T WithStore<T>(Func<T> work)
        {
            using (var gate = new Mutex(false, _mutexName))
            {
                bool held = false;
                try
                {
                    try { held = gate.WaitOne(TimeSpan.FromSeconds(5)); }
                    catch (AbandonedMutexException) { held = true; }
                    if (!held) throw new InvalidOperationException("The list of saved pictures is in use by another DeepCarve window. Try again.");
                    return work();
                }
                finally { if (held) gate.ReleaseMutex(); }
            }
        }

        // ---- the upload ----------------------------------------------------------------------------------

        /// <summary>
        /// Uploads a saved picture into its slot of the order's Documents and writes the outcome on its record. Never throws
        /// and never touches the saved files. Every refusal or failure keeps it as "Saved here only" (Upload tries again),
        /// except "not signed in" and a sample order, which are not written on the record.
        /// </summary>
        public async Task<PictureUploadOutcome> UploadAsync(IDeepCarveClient client, PictureRecord pic)
        {
            if (pic == null) return new PictureUploadOutcome { Ok = false, Message = "That picture is not in the saved list on this PC." };
            if (pic.Uploaded) return new PictureUploadOutcome { Picture = pic, Ok = true, Message = "Already uploaded to DeepCarve." };
            if (pic.SlotId == null)
                return new PictureUploadOutcome { Picture = pic, Ok = false, Message = "This picture is saved on this PC only: it is not a ceramic or etching picture, so it has no place in the order's documents." };
            string claim = pic.PictureId ?? pic.FilePath ?? "";
            lock (InFlight) if (!InFlight.Add(claim)) return new PictureUploadOutcome { Picture = pic, Ok = false, Message = "This picture is already being uploaded." };
            try { return await UploadClaimedAsync(client, pic); }
            finally { lock (InFlight) InFlight.Remove(claim); }
        }

        private async Task<PictureUploadOutcome> UploadClaimedAsync(IDeepCarveClient client, PictureRecord pic)
        {
            ProofUploadResult result;
            try
            {
                if (pic.Sample) result = ProofUploadResult.Fail("sample", "This picture was saved for a sample order. It cannot be uploaded to DeepCarve.");
                else if (client == null || !client.IsConnected) result = ProofUploadResult.Fail("notSignedIn", ProofUploader.NotSignedIn);
                else
                {
                    var now = Find(pic.PictureId);              // the other program (docker / DeepCarve Files) may have uploaded it meanwhile
                    if (now != null && now.Uploaded)
                        return new PictureUploadOutcome { Picture = now, Ok = true, Message = "Already uploaded to DeepCarve." };
                    var file = !string.IsNullOrEmpty(pic.FilePath) && File.Exists(pic.FilePath) ? pic.FilePath
                             : !string.IsNullOrEmpty(pic.LocalPath) && File.Exists(pic.LocalPath) ? pic.LocalPath : pic.FilePath;
                    result = await client.UploadOrderDocumentToSlotAsync(pic.OrderId, pic.SlotId.Value, pic.SlotName, file,
                                                                         Path.GetFileName(pic.FilePath ?? file ?? "picture"))
                             ?? ProofUploadResult.Fail("error", "DeepCarve gave no answer.");
                }
            }
            catch (Exception ex)
            {
                _log("picture upload: failed: " + ex.GetType().Name + ": " + ex.Message);
                result = ProofUploadResult.Fail("error", "The picture could not be uploaded (" + ex.Message.TrimEnd('.') + ").");
            }

            // "noFile": the picture is gone from this PC or cannot be read, so it is not "kept here" and Upload cannot help:
            // it is not Saved here only (like signed out and sample), but the reason is still written on the record.
            bool noFile = !result.Ok && result.Reason == "noFile";
            bool hereOnly = !result.Ok && !noFile && result.Reason != "notSignedIn" && result.Reason != "sample";
            bool timedOut = !result.Ok && result.Reason == "timeout";
            string keptAt = null;
            if (noFile && !(!string.IsNullOrEmpty(pic.FilePath) && File.Exists(pic.FilePath))
                       && !(!string.IsNullOrEmpty(pic.LocalPath) && File.Exists(pic.LocalPath)))
                result.Message = "The picture is no longer on this PC (it was moved or deleted), so it cannot be uploaded.";
            if (hereOnly)
            {
                keptAt = !string.IsNullOrEmpty(pic.LocalPath) && File.Exists(pic.LocalPath) ? pic.LocalPath : null;
                if (keptAt == null && !string.IsNullOrEmpty(pic.FilePath) && File.Exists(pic.FilePath))
                {
                    keptAt = LocalFiles.Keep(pic.FilePath, LocalFolderOf(pic.OrderId), out var keepProblem);
                    if (keptAt == null) _log("picture upload: no copy in the local documents folder: " + keepProblem);
                }
                var where = keptAt != null ? Path.GetDirectoryName(keptAt) : Path.GetDirectoryName(pic.FilePath ?? "");
                var said = (result.Message ?? "DeepCarve did not take the picture.").TrimEnd();
                // said once only: a message that already says the file is on this PC gets no second sentence (Show in folder is on the row)
                bool saysHere = said.IndexOf("on this PC", StringComparison.OrdinalIgnoreCase) >= 0;
                result.Message = saysHere ? said : said + " The picture is kept on this PC in " + where + ".";
            }
            string notNoted = null;
            if (result.Ok || hereOnly || noFile)
            {
                PictureRecord saved = null;
                try
                {
                    saved = RecordUpload(pic.PictureId, result.Ok, result.MediaId, result.Ok ? null : result.Message, hereOnly, keptAt, timedOut);
                    if (saved == null) _log("picture upload: the picture is no longer in the saved list; the outcome is not recorded");
                }
                catch (Exception ex)
                {
                    _log("picture upload: the outcome could not be recorded: " + ex.Message);
                    // after a restart the picture would offer Upload again, and a second copy could go to DeepCarve: said now
                    if (result.Ok)
                        notNoted = "Uploaded to DeepCarve (" + pic.SlotName + "), but this PC could not note it in its list of pictures. " +
                                         "If Upload shows again later, check the order's documents in DeepCarve first.";
                }
                if (saved != null) pic = saved;
                else
                {
                    // not written to the list on disk: the page still gets the true outcome
                    if (result.Ok) { pic.Uploaded = true; pic.UploadedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"); pic.MediaId = result.MediaId; pic.UploadError = null; pic.KeptHereOnly = false; pic.UploadTimedOut = false; }
                    else if (!pic.Uploaded) { pic.UploadError = result.Message; pic.KeptHereOnly = hereOnly; pic.UploadTimedOut = timedOut; }
                    if (keptAt != null) pic.LocalPath = keptAt;
                }
            }
            _log("picture upload: " + (result.Ok ? "uploaded to " : "not uploaded (" + result.Reason + ") to ") + pic.SlotName + ": " + Path.GetFileName(pic.FilePath ?? ""));
            return new PictureUploadOutcome
            {
                Picture = pic,
                Ok = result.Ok,
                Message = result.Ok ? (notNoted ?? "Uploaded to DeepCarve (" + pic.SlotName + ").") : result.Message,
                HereOnly = hereOnly,
                TimedOut = timedOut
            };
        }

        // ---- a picture brought in: check it, make a preview -----------------------------------------------

        /// <summary>What the page shows while it asks Ceramic or Etching: { path, name, size, format, preview?, pixelWidth?, pixelHeight? }.</summary>
        public static object Check(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("No picture was given.");
            if (Directory.Exists(path)) throw new InvalidOperationException("That is a folder. Bring in one picture.");
            if (!File.Exists(path)) throw new InvalidOperationException("The picture was not found: " + path);
            if (!PictureSlots.IsPicture(path))
                throw new InvalidOperationException(Path.GetFileName(path) + " is not a picture. Pictures are " + PictureSlots.FormatWords + " files.");
            var info = new FileInfo(path);
            if (info.Length == 0) throw new InvalidOperationException(info.Name + " is empty (0 bytes).");
            string preview = null; int pw = 0, ph = 0;
            try { preview = Preview(path, out pw, out ph); }
            catch (Exception ex) { Log.Write("picture preview not made (" + ExtensionOf(path) + "): " + ex.Message); }
            return new
            {
                path = info.FullName,
                name = PastedName(info) ?? info.Name,
                size = info.Length,
                format = ExtensionOf(path).TrimStart('.'),
                preview,
                pixelWidth = pw > 0 ? (int?)pw : null,
                pixelHeight = ph > 0 ? (int?)ph : null,
                pasted = PastedName(info) != null
            };
        }

        /// <summary>A small PNG data: URL of the picture (what Windows can read: JPG, PNG, GIF, BMP, TIF, and WebP or HEIC
        /// when their Windows extensions are installed).</summary>
        private static string Preview(string path, out int pixelWidth, out int pixelHeight)
        {
            using (var fs = File.OpenRead(path))
            {
                var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(fs,
                    System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                pixelWidth = frame.PixelWidth; pixelHeight = frame.PixelHeight;
                System.Windows.Media.Imaging.BitmapSource src = frame;
                double scale = (double)PreviewMaxPixels / Math.Max(1, Math.Max(frame.PixelWidth, frame.PixelHeight));
                if (scale < 1) src = new System.Windows.Media.Imaging.TransformedBitmap(frame, new System.Windows.Media.ScaleTransform(scale, scale));
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(src));
                using (var ms = new MemoryStream())
                {
                    enc.Save(ms);
                    return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                }
            }
        }

        // ---- a pasted picture (no file of its own) ----------------------------------------------------------

        /// <summary>Where pasted pictures wait until they are saved: %TEMP%\DeepCarve-pictures\&lt;id&gt;\&lt;name&gt;.</summary>
        public static string PasteRoot => Path.Combine(Path.GetTempPath(), "DeepCarve-pictures");

        private const long MaxPasteBytes = 100L * 1024 * 1024;

        /// <summary>Writes a pasted picture (a data: URL from the page) to a file of its own under <see cref="PasteRoot"/>
        /// and returns its path. Waiting pictures more than a day old are deleted first.</summary>
        public static string FromDataUrl(string dataUrl, string name)
        {
            CleanPasted();
            var text = dataUrl ?? "";
            int comma = text.IndexOf(',');
            if (!text.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || comma < 0 || text.IndexOf(";base64", 0, comma, StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidOperationException("The pasted picture could not be read.");
            var mime = text.Substring(5, text.IndexOf(';', 5) - 5).Trim().ToLowerInvariant();
            byte[] bytes;
            try { bytes = Convert.FromBase64String(text.Substring(comma + 1)); }
            catch (FormatException) { throw new InvalidOperationException("The pasted picture could not be read."); }
            if (bytes.Length == 0) throw new InvalidOperationException("The pasted picture is empty.");
            if (bytes.Length > MaxPasteBytes) throw new InvalidOperationException("The pasted picture is too large (over 100 MB).");

            var file = Clean(Path.GetFileName(name ?? ""));
            if (!PictureSlots.IsPicture(file))
            {
                var ext = ExtensionForMime(mime);
                if (ext == null) throw new InvalidOperationException("What was pasted is not a picture. Pictures are " + PictureSlots.FormatWords + " files.");
                file = (Path.GetFileNameWithoutExtension(file).Length > 0 ? Path.GetFileNameWithoutExtension(file) : "Pasted picture") + ext;
            }
            var dir = Path.Combine(PasteRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, file);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        /// <summary>A new empty folder under <see cref="PasteRoot"/> for files made from the CorelDRAW selection (Make ceramic
        /// files, Make etching BMP) until they are saved; <see cref="ForgetPasted"/> deletes it afterwards.</summary>
        public static string NewPasteFolder()
        {
            CleanPasted();
            var dir = Path.Combine(PasteRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>Deletes the folder of a pasted picture once it is saved (nothing else is ever deleted).</summary>
        public static void ForgetPasted(string path)
        {
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(path ?? ""));
                if (dir != null && IsPasteFolder(dir)) Directory.Delete(dir, true);
            }
            catch { /* left for the clean-up of old pasted pictures */ }
        }

        private static bool IsPasteFolder(string dir)
        {
            var root = Path.GetFullPath(PasteRoot).TrimEnd('\\');
            var parent = Path.GetDirectoryName(dir.TrimEnd('\\'));
            var leaf = Path.GetFileName(dir.TrimEnd('\\'));
            return parent != null && string.Equals(parent.TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase)
                   && leaf.Length == 32 && leaf.All(Uri.IsHexDigit);
        }

        private static string PastedName(FileInfo info)
            => info.Directory != null && IsPasteFolder(info.Directory.FullName) ? info.Name : null;

        private static void CleanPasted()
        {
            try
            {
                if (!Directory.Exists(PasteRoot)) return;
                var cutoff = DateTime.UtcNow.AddDays(-1);
                foreach (var d in Directory.GetDirectories(PasteRoot))
                {
                    try { if (IsPasteFolder(d) && Directory.GetLastWriteTimeUtc(d) < cutoff) Directory.Delete(d, true); }
                    catch { /* in use: the next time */ }
                }
            }
            catch { /* best effort */ }
        }

        private static string ExtensionForMime(string mime)
        {
            switch (mime)
            {
                case "image/png": return ".png";
                case "image/jpeg":
                case "image/jpg": return ".jpg";
                case "image/gif": return ".gif";
                case "image/bmp": return ".bmp";
                case "image/webp": return ".webp";
                case "image/tiff": return ".tif";
                case "image/heic": return ".heic";
                default: return null;
            }
        }
    }

    /// <summary>
    /// The page actions for ceramic and etching pictures, the same in the CorelDRAW docker (Docker\WebBridge.cs) and in
    /// DeepCarve Files (src\DeepCarveFiles\FilesBridge.cs):
    ///   pictureSlots                       the choices and the formats asked about (from PictureSlots)
    ///   checkPicture  { path? | dataUrl, name } (+ a dropped file)   the picture brought in, with a preview
    ///   pickPicture                        Add picture: the Windows Open dialog for pictures
    ///   savePicture   { orderId, use, kind, path, name? }            save, then upload into the order's Documents
    ///   uploadPicture { pictureId }        try the upload again ("Saved here only" / "Saved, not uploaded")
    ///   listPictures  { orderId }
    /// </summary>
    public static class PictureActions
    {
        public static bool Handles(string action)
        {
            switch (action)
            {
                case "pictureSlots":
                case "checkPicture":
                case "pickPicture":
                case "savePicture":
                case "uploadPicture":
                case "listPictures":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The picture actions that need an active DeepCarve subscription (like dropFile / submitProof).</summary>
        public static bool Locked(string action)
            => action == "checkPicture" || action == "pickPicture" || action == "savePicture" || action == "uploadPicture"
               || action == "makeCeramicFiles" || action == "makeEtchingBmp";     // the CorelDRAW docker only (Proofs\PictureMake.cs)

        /// <summary>
        /// Make ceramic files and Make etching BMP (CorelDRAW docker): the files made from the selection (temp files under
        /// <see cref="PictureService.PasteRoot"/>) are saved like any picture (numbered names, never replacing a file), then
        /// each is uploaded into its slot the same way as Save picture ("Saved here only" + Upload on a refusal). The temp
        /// files are deleted afterwards, also when a save fails.
        /// Returns { pictures: [record], uploads: [{ ok, message, hereOnly, timedOut }], note, problem } or { error }.
        /// </summary>
        public static async Task<object> SaveMadeAsync(string orderId, IReadOnlyList<MadePicture> made, string note, IDeepCarveClient client,
                                                       PictureService pictures)
        {
            var recs = new List<PictureRecord>();
            var ups = new List<object>();
            var problems = new List<string>();
            try
            {
                foreach (var m in made ?? new MadePicture[0])
                {
                    try
                    {
                        recs.Add(pictures.Save(orderId, m.Use, m.Kind, m.File, sample: client == null || !client.IsConnected,
                                               originalName: Path.GetFileName(m.File)));
                    }
                    // round 11 review: one file that cannot be saved no longer stops the others (the PNG proof is still
                    // saved when the print PDF is not); every problem is said, and the temp files are still deleted below
                    catch (Exception ex) { if (!problems.Contains(ex.Message)) problems.Add(ex.Message); }
                }
            }
            finally
            {
                foreach (var m in made ?? new MadePicture[0]) PictureService.ForgetPasted(m.File);
            }
            for (int i = 0; i < recs.Count; i++)
            {
                var up = await pictures.UploadAsync(client, recs[i]);
                if (up.Picture != null) recs[i] = up.Picture;
                ups.Add(new { ok = up.Ok, message = up.Message, hereOnly = up.HereOnly, timedOut = up.TimedOut });
            }
            string problem = problems.Count == 0 ? null : string.Join(" ", problems);
            if (recs.Count == 0) return new { error = problem ?? "Nothing was saved." };
            return new { pictures = recs, uploads = ups, note, problem };
        }

        public static async Task<object> RunAsync(string action, JObject payload, string droppedPath, IDeepCarveClient client,
                                                  PictureService pictures, System.Windows.Window owner)
        {
            payload = payload ?? new JObject();
            switch (action)
            {
                case "pictureSlots":
                    return new
                    {
                        slots = PictureSlots.Table.Select(s => new { use = s.Use, kind = s.Kind, slotId = s.SlotId, slotName = s.SlotName, what = s.What }).ToList(),
                        formats = PictureSlots.Formats
                    };
                case "checkPicture":
                {
                    var path = droppedPath;
                    if (path == null && !string.IsNullOrEmpty((string)payload["dataUrl"]))
                        path = PictureService.FromDataUrl((string)payload["dataUrl"], (string)payload["name"]);
                    if (path == null) path = (string)payload["path"];
                    if (path == null) throw new InvalidOperationException("Drag one picture from a Windows folder, paste it, or press Add picture.");
                    return new { picture = PictureService.Check(path) };
                }
                case "pickPicture":
                {
                    var chosen = PickPicture(owner);
                    return chosen == null ? (object)new { cancelled = true } : new { picture = PictureService.Check(chosen) };
                }
                case "savePicture":
                {
                    var source = (string)payload["path"];
                    var rec = pictures.Save((string)payload["orderId"], (string)payload["use"], (string)payload["kind"], source,
                                            sample: client == null || !client.IsConnected,      // signed out: the order is a sample order
                                            originalName: (string)payload["name"]);
                    PictureService.ForgetPasted(source);
                    if (rec.SlotId == null) return new { picture = rec };
                    // The picture is saved. The upload (into the order's Documents) comes after it and never undoes it.
                    var up = await pictures.UploadAsync(client, rec);
                    return new { picture = up.Picture ?? rec, upload = new { ok = up.Ok, message = up.Message, hereOnly = up.HereOnly, timedOut = up.TimedOut } };
                }
                case "uploadPicture":
                {
                    var up = await pictures.UploadAsync(client, pictures.Find((string)payload["pictureId"]));
                    return new { picture = up.Picture, upload = new { ok = up.Ok, message = up.Message, hereOnly = up.HereOnly, timedOut = up.TimedOut } };
                }
                case "listPictures":
                    return new { pictures = pictures.List((string)payload["orderId"]) };
                default:
                    return new { error = "Unknown action '" + action + "'" };
            }
        }

        /// <summary>Add picture: the Windows Open dialog, for pictures only. Null when it was closed.</summary>
        private static string PickPicture(System.Windows.Window owner)
        {
            var pattern = string.Join(";", PictureSlots.Formats.Select(f => "*." + f));
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Add a picture (ceramic, etching or other)",
                Filter = "Pictures (" + pattern + ")|" + pattern,
                CheckFileExists = true,
                Multiselect = false
            };
            bool? ok = owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
            return ok == true ? dlg.FileName : null;
        }
    }
}
