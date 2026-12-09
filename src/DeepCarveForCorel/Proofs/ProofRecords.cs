using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Corel.Interop.VGCore;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Proofs
{
    /// <summary>What the confirm screen shows about the artwork that was dropped or picked.</summary>
    public sealed class ArtworkInfo
    {
        public int Count { get; set; }                 // selected objects
        public double WidthInches { get; set; }
        public double HeightInches { get; set; }
        public string DocumentName { get; set; }
        public string DataUrl { get; set; }            // PNG preview, data: URL (null: a file with no picture to show)
        // Set when the artwork is a file from a Windows folder (DeepCarve Files) and not a CorelDRAW selection.
        public bool FromFile { get; set; }
        public string FileName { get; set; }
        public string Format { get; set; }             // the file's own format: pdf, png, svg ...
        public long SizeBytes { get; set; }
        public int PixelWidth { get; set; }            // pictures only
        public int PixelHeight { get; set; }
    }

    /// <summary>One submitted proof. Order-level by default; item-level when the order is split.</summary>
    public sealed class ProofRecord : IUploadRecord
    {
        string IUploadRecord.Id => ProofId;
        public string ProofId { get; set; }
        public string OrderId { get; set; }
        public List<int> ItemNumbers { get; set; } = new List<int>();
        public bool WholeOrder { get; set; }
        public int Version { get; set; }
        public string Notes { get; set; }
        public bool Send { get; set; }                 // "send the proof to the customer" was ticked
        public string Format { get; set; }             // pdf | png | jpg
        public string FilePath { get; set; }
        public string CreatedAt { get; set; }          // ISO 8601, local time
        public bool Uploaded { get; set; }             // true once the proof file is in the order's documents in DeepCarve (Design Proof)
        public bool Emailed { get; set; }              // false until the proof email exists (no DeepCarve call yet)
        // The upload: when it went up and the id DeepCarve gave the document file, or why it did not go up.
        // Left out of proofs.json while empty, so records saved before the upload existed stay as they are.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string UploadedAt { get; set; }    // ISO 8601, local time
        // The DeepCarve site it was uploaded to (round 8 review: a beta test build shares this list); none on proofs
        // uploaded before, which count for production only (ProofService.LastProofUpload).
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string Site { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string UploadError { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string MediaId { get; set; }
        // true: saved for a built-in SAMPLE order (signed out). Such a proof is never uploaded and never counts
        // for a real order with the same number. Left out of proofs.json while false, as above.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Sample { get; set; }
        // The local documents folder (Proofs\LocalFiles.cs): the copy kept there, the address of the file DeepCarve
        // keeps when its answer gave one (for a download when the file is gone from this PC), and true while DeepCarve
        // refuses the file ("Saved here only"). Left out of proofs.json while empty, as above.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string LocalPath { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string MediaUrl { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool KeptHereOnly { get; set; }
    }

    /// <summary>One plot job: the artwork for a single piece (line item), saved for plotting.</summary>
    public sealed class PlotRecord : IUploadRecord
    {
        string IUploadRecord.Id => PlotId;
        string IUploadRecord.MediaUrl { get => null; set { } }     // a plot file keeps no download address
        public string PlotId { get; set; }
        public string OrderId { get; set; }
        public int ItemNumber { get; set; }
        public int Slot { get; set; } = 1;             // which plot file of the piece: 1, 2, 3 ...
        public string Notes { get; set; }
        public string Format { get; set; }             // svg | pdf | dxf | plt | eps
        public string FilePath { get; set; }
        public string CreatedAt { get; set; }          // ISO 8601, local time
        public bool Uploaded { get; set; }             // true once the file is in the order's documents in DeepCarve (Cut File)
        // the copy in the local documents folder (Proofs\LocalFiles.cs); left out of plots.json while empty
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string LocalPath { get; set; }
        // The upload into the order's documents (Proofs\ProofUploader.cs), as on ProofRecord: when it went up and the id
        // DeepCarve gave the document file, or why it did not go up, and true while DeepCarve refuses the file ("Saved
        // here only"). Left out of plots.json while empty, so records saved before the upload existed stay as they are.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string UploadedAt { get; set; }    // ISO 8601, local time
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string UploadError { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string MediaId { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool KeptHereOnly { get; set; }
        // true: saved for a built-in SAMPLE order (signed out); never uploaded. Left out of plots.json while false.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Sample { get; set; }
    }
}
