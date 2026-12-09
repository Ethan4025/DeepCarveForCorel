using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Corel.Interop.VGCore;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Proofs
{
    /// <summary>
    /// Turns the current CorelDRAW selection into a proof file. Runs on CorelDRAW's UI thread
    /// (WebView2 raises WebMessageReceived there), so the object model is called directly.
    /// The files are saved in the order's folder and listed in %LOCALAPPDATA%\DeepCarveForCorel\proofs;
    /// the upload to DeepCarve (Proofs\ProofUploader.cs) comes after the save and never undoes it.
    /// </summary>
    // Split in parts: ProofService.cs (capture and save), ProofService.Export.cs (writing the files),
    // ProofService.Store.cs (proofs.json and plots.json); the records are in ProofRecords.cs.
    public sealed partial class ProofService
    {
        private const int PreviewMaxPixels = 1600;     // long side of the on-screen preview
        private const int ExportMaxPixels = 4800;      // long side of a PNG/JPG proof
        private const int ExportDpi = 300;
        private const string StoreMutexName = "DeepCarveForCorel.ProofStore";
        private static readonly string[] ProofFormats = { "pdf", "png", "jpg" };      // SVG is for plot files only
        private static readonly string[] PlotFormats = { "svg", "pdf", "dxf", "plt", "eps" };

        private readonly object _corelApp;
        private Document _capturedDoc;                 // the document the artwork was captured from
        private ShapeRange _captured;                  // the artwork shown on the confirm screen
        private string _previewPng;
        private string _pickedFile;                    // DeepCarve Files: the file shown on the confirm screen
        private long _pickedLength;                    // ... as it was when it was shown
        private DateTime _pickedWriteUtc;

        public ProofService(object corelApp) { _corelApp = corelApp; }

        public static string ProofRoot => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "proofs");

        public static string PlotRoot => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "plots");

        // the confirm-screen previews: their own folder, so the start-up clean-up only ever sees previews
        private static string PreviewRoot => Path.Combine(ProofRoot, "previews");

        private static string StorePath => Path.Combine(ProofRoot, "proofs.json");
        private static string PlotStorePath => Path.Combine(PlotRoot, "plots.json");

        // ---- artwork ---------------------------------------------------------------

        /// <summary>Exports a preview of what is selected on the page and remembers that selection.</summary>
        public ArtworkInfo CaptureSelection()
        {
            var app = App();
            var doc = app.ActiveDocument ?? throw new InvalidOperationException("Open the design in CorelDRAW first.");
            var sel = doc.SelectionRange;
            if (sel == null || sel.Count == 0)
                throw new InvalidOperationException("Nothing is selected. Select the finished artwork on the page, then try again.");

            double w = app.ConvertUnits(sel.SizeWidth, doc.Unit, cdrUnit.cdrInch);
            double h = app.ConvertUnits(sel.SizeHeight, doc.Unit, cdrUnit.cdrInch);

            // One preview file per capture: another docker or CorelDRAW window must not replace it.
            Directory.CreateDirectory(PreviewRoot);
            var png = Path.Combine(PreviewRoot, "preview-" + Guid.NewGuid().ToString("N") + ".png");
            ExportBitmap(doc, png, cdrFilter.cdrPNG, DpiFor(w, h, 150, PreviewMaxPixels), true);

            var old = _previewPng;
            _pickedFile = null;
            _capturedDoc = doc;
            _captured = sel;
            _previewPng = png;
            TryDelete(old);
            return new ArtworkInfo
            {
                Count = sel.Count,
                WidthInches = Math.Round(w, 2),
                HeightInches = Math.Round(h, 2),
                DocumentName = doc.Name,
                DataUrl = "data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(png))
            };
        }

        /// <summary>
        /// At docker start: deletes the confirm-screen previews (preview-&lt;guid&gt;.png in proofs\previews) that are
        /// more than a day old. A recent one is never touched: another CorelDRAW window or DeepCarve Files may still
        /// need it for Save. Only that folder is looked at: proofs.json, its backup and the store's temp file are
        /// never touched, and neither are previews that older versions left in the proofs folder itself.
        /// </summary>
        public static void DeleteOldPreviews()
        {
            try
            {
                if (!Directory.Exists(PreviewRoot)) return;
                var cutoff = DateTime.UtcNow.AddDays(-1);
                int deleted = 0;
                foreach (var file in Directory.GetFiles(PreviewRoot, "preview-*.png", SearchOption.TopDirectoryOnly))
                {
                    var name = Path.GetFileName(file);
                    // only the names CaptureSelection makes: "preview-" + 32 hex digits + ".png"
                    if (name.Length != 8 + 32 + 4 || !name.StartsWith("preview-", StringComparison.OrdinalIgnoreCase)
                        || !name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                        || !name.Substring(8, 32).All(Uri.IsHexDigit)) continue;
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) >= cutoff) continue;
                        File.Delete(file);
                        deleted++;
                    }
                    catch { /* in use or gone: left for the next start */ }
                }
                if (deleted > 0) Log.Write("proofs: " + deleted + " old preview picture(s) deleted");
            }
            catch (Exception ex) { Log.Write("proofs: old previews not cleaned up: " + ex.Message); }
        }

        // ---- artwork from a file (DeepCarve Files) -----------------------------------

        public static string FormatOf(string path)
        {
            var ext = (Path.GetExtension(path) ?? "").TrimStart('.').ToLowerInvariant();
            return ext == "jpeg" ? "jpg" : ext;
        }

        public static bool IsProofFormat(string format) => Array.IndexOf(ProofFormats, format) >= 0;
        public static bool IsPlotFormat(string format) => Array.IndexOf(PlotFormats, format) >= 0;

        /// <summary>Takes a file from a Windows folder as the artwork: checks that its format suits the
        /// kind of job ("proof" or "plot"), makes a preview when it is a picture, and remembers it.
        /// The file is only read; Save / SavePlot copy it into the order's folder.</summary>
        public ArtworkInfo CaptureFile(string path, string kind)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("No file was chosen.");
            if (Directory.Exists(path)) throw new InvalidOperationException("That is a folder. Choose one file.");
            if (!File.Exists(path)) throw new InvalidOperationException("The file was not found: " + path);
            var format = FormatOf(path);
            bool plot = kind == "plot";
            if (!(plot ? IsPlotFormat(format) : IsProofFormat(format)))
                throw new InvalidOperationException((plot
                    ? "A plot file must be an SVG, PDF, DXF, PLT or EPS file. "
                    : "A proof must be a PDF, PNG or JPG file. ") +
                    Path.GetFileName(path) + " is " + (format.Length == 0 ? "a file with no extension." : "a ." + format + " file."));
            var info = new FileInfo(path);
            if (info.Length == 0) throw new InvalidOperationException(info.Name + " is empty (0 bytes).");

            var art = new ArtworkInfo { Count = 1, FromFile = true, FileName = info.Name, Format = format, SizeBytes = info.Length };
            try
            {
                if (format == "png" || format == "jpg")
                {
                    art.DataUrl = PicturePreview(path, out int pw, out int ph);
                    art.PixelWidth = pw; art.PixelHeight = ph;
                }
                else if (format == "svg" && info.Length <= 2 * 1024 * 1024)
                    art.DataUrl = "data:image/svg+xml;base64," + Convert.ToBase64String(File.ReadAllBytes(path));
            }
            catch (Exception ex) { Log.Write("file preview failed for " + path + ": " + ex.Message); art.DataUrl = null; }

            _pickedFile = info.FullName;
            _pickedLength = info.Length; _pickedWriteUtc = info.LastWriteTimeUtc;
            _captured = null; _capturedDoc = null;
            TryDelete(_previewPng); _previewPng = null;
            return art;
        }

        /// <summary>A PNG data: URL of a picture file, scaled down to the preview size.</summary>
        private static string PicturePreview(string path, out int pixelWidth, out int pixelHeight)
        {
            using (var fs = File.OpenRead(path))
            {
                var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(fs,
                    System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                pixelWidth = frame.PixelWidth; pixelHeight = frame.PixelHeight;
                System.Windows.Media.Imaging.BitmapSource src = frame;
                double scale = (double)PreviewMaxPixels / Math.Max(1, Math.Max(frame.PixelWidth, frame.PixelHeight));
                if (scale < 1)
                    src = new System.Windows.Media.Imaging.TransformedBitmap(frame, new System.Windows.Media.ScaleTransform(scale, scale));
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(src));
                using (var ms = new MemoryStream())
                {
                    enc.Save(ms);
                    return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                }
            }
        }

        /// <summary>Copies the chosen file to dir\name.format; the original stays where it is.</summary>
        private string CopyPicked(string dir, string name, string format)
        {
            var source = _pickedFile;
            if (!File.Exists(source))
                throw new InvalidOperationException("The file is no longer there: " + source + ". Choose it again.");
            // Only the file that was shown on the confirm screen is saved, never a later version of it.
            var now = new FileInfo(source);
            if (now.Length != _pickedLength || now.LastWriteTimeUtc != _pickedWriteUtc)
                throw new InvalidOperationException(now.Name + " has changed since it was chosen. Go back and choose it again.");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, name + "." + format);
            var tmp = Path.Combine(dir, name + ".tmp-" + Guid.NewGuid().ToString("N") + "." + format);
            try
            {
                File.Copy(source, tmp, true);
                if (new FileInfo(tmp).Length == 0) throw new InvalidOperationException("The file could not be copied.");
                File.SetAttributes(tmp, File.GetAttributes(tmp) & ~FileAttributes.ReadOnly);
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            finally { TryDelete(tmp); }
            return file;
        }

        // ---- proofs ----------------------------------------------------------------

        /// <summary>Converts the captured artwork to the chosen format and records the proof. The proof file itself
        /// (PDF, PNG or JPG) is what goes into the order's documents in DeepCarve (Proofs\ProofUploader.cs).</summary>
        /// <param name="sample">The order is one of the built-in sample orders (signed out): the record says so.</param>
        /// <param name="order">The order, for the proof info bar (null: the order the docker last read, see
        /// <see cref="ProofInfoBar.Remember(Models.OrderSummary)"/>).</param>
        public ProofRecord Save(string orderId, IEnumerable<int> itemNumbers, bool wholeOrder, int version,
                                string notes, bool send, string format, bool sample = false,
                                Models.OrderSummary order = null)
        {
            if (string.IsNullOrWhiteSpace(orderId)) throw new InvalidOperationException("No order was given for this proof.");
            var items = (itemNumbers ?? Enumerable.Empty<int>()).Distinct().OrderBy(n => n).ToList();
            if (items.Count == 0) throw new InvalidOperationException("Choose at least one piece for this proof.");
            if (version < 0) throw new InvalidOperationException("The version number cannot be negative.");
            format = _pickedFile != null ? FormatOf(_pickedFile) : (format ?? "pdf").Trim().ToLowerInvariant();
            if (Array.IndexOf(ProofFormats, format) < 0)
                throw new InvalidOperationException("Unknown file format '" + format + "'.");

            var safeOrder = SafeName(orderId);
            var dir = Path.Combine(Artboards.ArtboardService.Root, safeOrder, "proofs");
            var name = safeOrder + "-v" + version + (wholeOrder ? "" : "-item" + string.Join("-", items));
            // A proof saved again with the same version never replaces the earlier file.
            if (File.Exists(Path.Combine(dir, name + "." + format))) name += "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");

            // The frame and info bar around the whole proof (artwork from CorelDRAW only; a picked file is copied as it is).
            ProofInfo info = null;
            if (_pickedFile == null && ProofInfoBar.Enabled)
            {
                try
                {
                    var art = new List<Shape>();
                    if (_captured != null) foreach (Shape s in _captured) art.Add(s);
                    info = ProofInfoBar.Gather(orderId, version, items, wholeOrder, notes, art, order);
                }
                catch (Exception ex) { Log.Write("proof: info bar details not read, proof saved without the bar: " + ex.Message); info = null; }
            }

            var file = ExportCaptured(dir, new ExportTarget(name, format), new ExportTarget[0], info, plot: false);

            // Keep the picture the customer sheet uses next to the proof file.
            try { if (_previewPng != null && File.Exists(_previewPng)) File.Copy(_previewPng, Path.Combine(dir, name + ".preview.png"), true); }
            catch (Exception ex) { Log.Write("proof: preview copy failed: " + ex.Message); }

            var rec = new ProofRecord
            {
                ProofId = Guid.NewGuid().ToString("N"),
                OrderId = orderId,
                ItemNumbers = items,
                WholeOrder = wholeOrder,
                Version = version,
                Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
                Send = send,
                Format = format,
                FilePath = file,
                CreatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                Uploaded = false,
                Emailed = false,
                Sample = sample
            };
            // a second copy in the local documents folder, by order and piece; a failed copy never stops the save
            rec.LocalPath = LocalFiles.Keep(file, LocalFiles.FolderOf(rec), out var keepProblem);
            if (rec.LocalPath == null) Log.Write("proof: no copy in the local documents folder: " + keepProblem);
            AppendToStore(StorePath, rec);
            Log.Write("proof saved: " + file);
            return rec;
        }

        /// <summary>Saves the captured artwork as the plot job for one piece (line item) of an order. The saved file is
        /// what goes into the order's documents in DeepCarve (Cut File, Proofs\ProofUploader.cs).</summary>
        /// <param name="sample">The order is one of the built-in sample orders (signed out): the record says so.</param>
        public PlotRecord SavePlot(string orderId, int itemNumber, int slot, string notes, string format, bool sample = false)
        {
            if (slot < 1) slot = 1;
            if (slot > 20) throw new InvalidOperationException("A piece can have at most 20 plot files.");
            if (string.IsNullOrWhiteSpace(orderId)) throw new InvalidOperationException("No order was given for this plot job.");
            if (itemNumber <= 0) throw new InvalidOperationException("Drop the artwork on the piece it belongs to.");
            format = _pickedFile != null ? FormatOf(_pickedFile) : (format ?? "svg").Trim().ToLowerInvariant();
            if (Array.IndexOf(PlotFormats, format) < 0)
                throw new InvalidOperationException("Unknown file format '" + format + "'.");

            var safeOrder = SafeName(orderId);
            // Every plot job keeps its own file: a later job for the same piece never replaces an earlier one.
            var plotId = Guid.NewGuid().ToString("N");
            var plotDir = Path.Combine(Artboards.ArtboardService.Root, safeOrder, "plots");
            var plotName = safeOrder + "-" + itemNumber + "-plot" + slot + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            if (File.Exists(Path.Combine(plotDir, plotName + "." + format))) plotName += "-" + plotId.Substring(0, 4);
            var file = ExportCaptured(plotDir, new ExportTarget(plotName, format), new ExportTarget[0], null, plot: true);
            var rec = new PlotRecord
            {
                PlotId = plotId,
                OrderId = orderId,
                ItemNumber = itemNumber,
                Slot = slot,
                Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
                Format = format,
                FilePath = file,
                CreatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                Uploaded = false,
                Sample = sample
            };
            rec.LocalPath = LocalFiles.Keep(file, LocalFiles.FolderOf(rec), out var keepProblem);
            if (rec.LocalPath == null) Log.Write("plot job: no copy in the local documents folder: " + keepProblem);
            AppendToStore(PlotStorePath, rec);
            Log.Write("plot job saved: " + file);
            return rec;
        }

        internal static string SafeName(string orderId)
            => string.Concat(orderId.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_'));

        // ---- helpers ---------------------------------------------------------------

        private Application App()
        {
            var app = _corelApp as Application;
            if (app == null) throw new InvalidOperationException("CorelDRAW is not available to the DeepCarve Orders docker.");
            return app;
        }

        private static void TryDelete(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); }
            catch { /* best effort */ }
        }

        /// <summary>Largest resolution up to <paramref name="wanted"/> that keeps the long side within the pixel cap.</summary>
        private static int DpiFor(double widthIn, double heightIn, int wanted, int maxPixels)
        {
            double longest = Math.Max(widthIn, heightIn);
            if (longest <= 0) return wanted;
            return (int)Math.Max(12, Math.Min(wanted, Math.Floor(maxPixels / longest)));
        }

        private static void ExportBitmap(Document doc, string file, cdrFilter filter, int dpi, bool transparent)
        {
            var export = doc.ExportBitmap(file, filter, cdrExportRange.cdrSelection, cdrImageType.cdrRGBColorImage,
                0, 0, dpi, dpi, cdrAntiAliasingType.cdrNormalAntiAliasing, false, transparent, true, false,
                cdrCompressionType.cdrCompressionNone, null, null);
            export.Finish();
        }
    }
}
