using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DeepCarve.Corel.Models;
using DeepCarve.Corel.Proofs;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// The 3D Proof's file rules (batch p3c, docs\Proof3D.md), pure so Proof3DSelfTest checks them without CorelDRAW,
    /// DeepCarve or the real proofs: the page's pieces of a file (<see cref="Chunks"/>), the checks a .glb and a .usdz must
    /// pass before they are written (<see cref="CheckGlb"/>, <see cref="CheckUsdz"/>), numbered names that never replace a
    /// file (<see cref="FreeStem"/>), the picture's proof version (<see cref="NextVersion"/>) and pieces
    /// (<see cref="PictureItems"/>), and the order of the save and upload steps (<see cref="SavePictureAsync"/>).
    /// </summary>
    internal static class Proof3DFiles
    {
        public const long MaxPictureBytes = 30L * 1024 * 1024;
        public const long MaxArBytes = 25L * 1024 * 1024;
        public const string NotWhole = "The file did not arrive whole from the 3D Proof. Try again.";
        public const string ArBad = "The AR file did not pass its check and was not saved.";
        public const string NoPieces = "Open the order in DeepCarve Orders first, so the picture knows the order's pieces.";

        // ------------------------------------------------------------------ the page's pieces of a file

        private static readonly Regex IdRx = new Regex("^[a-z0-9]{1,32}$", RegexOptions.CultureInvariant);

        /// <summary>
        /// A file the page sends in pieces (base64, in order: chunk {id, n, of, data}), put back together. A piece out of order,
        /// a changed count or a file over the size limit throws the file away. At most 4 files are held at once.
        /// </summary>
        internal sealed class Chunks
        {
            private sealed class Part { public int Of; public long Bytes; public readonly List<byte[]> Data = new List<byte[]>(); public long Born; }
            private readonly Dictionary<string, Part> _parts = new Dictionary<string, Part>(StringComparer.Ordinal);
            private readonly long _max;
            private long _clock;

            public Chunks(long max) { _max = max; }

            /// <summary>Adds piece n (0 first) of of; null when taken, else the plain words why the file was thrown away.</summary>
            public string Add(string id, int n, int of, string base64)
            {
                if (id == null || !IdRx.IsMatch(id) || of < 1 || of > 512 || n < 0 || n >= of) { if (id != null) _parts.Remove(id); return NotWhole; }
                if (n == 0)
                {
                    _parts.Remove(id);
                    while (_parts.Count >= 4) _parts.Remove(_parts.OrderBy(p => p.Value.Born).First().Key);
                    _parts[id] = new Part { Of = of, Born = ++_clock };
                }
                if (!_parts.TryGetValue(id, out var p) || p.Of != of || p.Data.Count != n) { _parts.Remove(id); return NotWhole; }
                byte[] bytes;
                try { bytes = Convert.FromBase64String(base64 ?? ""); }
                catch (FormatException) { _parts.Remove(id); return NotWhole; }
                p.Bytes += bytes.Length;
                if (p.Bytes > _max) { _parts.Remove(id); return "The file is too big to save (over " + (_max / (1024 * 1024)) + " MB)."; }
                p.Data.Add(bytes);
                return null;
            }

            /// <summary>The whole file, taken out of the store; null when it is missing or not every piece came.</summary>
            public byte[] Take(string id)
            {
                if (id == null || !_parts.TryGetValue(id, out var p)) return null;
                _parts.Remove(id);
                if (p.Data.Count != p.Of) return null;
                var all = new byte[p.Bytes];
                int at = 0;
                foreach (var b in p.Data) { Buffer.BlockCopy(b, 0, all, at, b.Length); at += b.Length; }
                return all;
            }

            public int Count => _parts.Count;
        }

        // ------------------------------------------------------------------ the checks

        public static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        public static bool IsPng(byte[] b) => b != null && b.Length > 33 && PngSignature.SequenceEqual(b.Take(8));

        private static uint U32(byte[] b, int at) => (uint)(b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24);
        private static int U16(byte[] b, int at) => b[at] | b[at + 1] << 8;

        private static uint[] _crcTable;

        /// <summary>The zip CRC-32 (CRC32("123456789") = CBF43926).</summary>
        public static uint Crc32(byte[] b, int at, int len)
        {
            if (_crcTable == null)
            {
                var t = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint c = i;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    t[i] = c;
                }
                _crcTable = t;
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = at; i < at + len; i++) crc = _crcTable[(crc ^ b[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        /// <summary>
        /// A glTF 2.0 binary (.glb) as the 3D Proof writes it: magic "glTF", version 2, the length is the byte count, a JSON
        /// chunk then a BIN chunk, both 4-byte aligned, the JSON reads, asset version 2.0, every POSITION has min and max and
        /// every buffer view fits the BIN chunk. Null when good, else what is wrong (for the log).
        /// </summary>
        public static string CheckGlb(byte[] b)
        {
            try
            {
                if (b == null || b.Length < 28) return "too short";
                if (U32(b, 0) != 0x46546C67) return "not glTF";
                if (U32(b, 4) != 2) return "not version 2";
                if (U32(b, 8) != b.Length) return "length is not the byte count";
                long jl = U32(b, 12);
                if (U32(b, 16) != 0x4E4F534A) return "first chunk is not JSON";
                if (jl % 4 != 0 || 20 + jl > b.Length) return "JSON chunk not aligned";
                var json = JObject.Parse(Encoding.UTF8.GetString(b, 20, (int)jl));
                long at = 20 + jl;
                long binLen = 0;
                if (at < b.Length)
                {
                    if (at + 8 > b.Length) return "BIN chunk header cut off";
                    binLen = U32(b, (int)at);
                    if (U32(b, (int)at + 4) != 0x004E4942) return "second chunk is not BIN";
                    if (binLen % 4 != 0 || at + 8 + binLen != b.Length) return "BIN chunk not aligned or not the rest of the file";
                }
                if ((string)json["asset"]?["version"] != "2.0") return "asset version is not 2.0";
                var views = json["bufferViews"] as JArray ?? new JArray();
                foreach (var v in views)
                {
                    long off = (long?)v["byteOffset"] ?? 0, len = (long?)v["byteLength"] ?? -1;
                    if (len < 0 || off % 4 != 0 || off + len > binLen) return "a buffer view is outside the BIN chunk";
                }
                var acc = json["accessors"] as JArray ?? new JArray();
                var meshes = json["meshes"] as JArray;
                if (meshes == null || meshes.Count == 0) return "no mesh";
                foreach (var m in meshes)
                    foreach (var p in (m["primitives"] as JArray) ?? new JArray())
                    {
                        var pi = (int?)p["attributes"]?["POSITION"];
                        if (pi == null || pi < 0 || pi >= acc.Count) return "a primitive has no POSITION";
                        var a = acc[pi.Value];
                        if (!(a["min"] is JArray mn) || !(a["max"] is JArray mx) || mn.Count != 3 || mx.Count != 3) return "a POSITION has no min and max";
                    }
                return null;
            }
            catch (Exception ex) { return "unreadable: " + ex.GetType().Name; }
        }

        /// <summary>
        /// A .usdz as the 3D Proof writes it: a zip whose entries are all stored (no compression, no data descriptors), each
        /// entry's data starting at a multiple of 64 bytes, the CRCs right, the first entry a .usda (with metersPerUnit and
        /// upAxis), and the central directory listing the same entries. Null when good, else what is wrong (for the log).
        /// </summary>
        public static string CheckUsdz(byte[] b)
        {
            try
            {
                if (b == null || b.Length < 22 + 30) return "too short";
                int eocd = b.Length - 22;
                if (U32(b, eocd) != 0x06054b50) return "no end of central directory";
                int total = U16(b, eocd + 10);
                long cdSize = U32(b, eocd + 12), cdAt = U32(b, eocd + 16);
                if (total < 1 || cdAt + cdSize != eocd) return "central directory not where it says";
                var names = new List<(string Name, long At)>();
                long pos = 0;
                while (pos < cdAt)
                {
                    int p = (int)pos;
                    if (U32(b, p) != 0x04034b50) return "local header missing at " + p;
                    int flags = U16(b, p + 6), method = U16(b, p + 8);
                    uint crc = U32(b, p + 14); long cs = U32(b, p + 18), us = U32(b, p + 22);
                    int nl = U16(b, p + 26), el = U16(b, p + 28);
                    if (flags != 0) return "flags set (data descriptor)";
                    if (method != 0) return "an entry is compressed";
                    if (cs != us) return "sizes differ";
                    string name = Encoding.UTF8.GetString(b, p + 30, nl);
                    long data = p + 30 + nl + el;
                    if (data % 64 != 0) return name + " data is not 64-byte aligned";
                    if (data + cs > cdAt) return name + " runs into the central directory";
                    if (Crc32(b, (int)data, (int)cs) != crc) return name + " CRC is wrong";
                    names.Add((name, pos));
                    pos = data + cs;
                }
                if (names.Count != total) return "central directory count does not match";
                if (!names[0].Name.EndsWith(".usda", StringComparison.OrdinalIgnoreCase)) return "first entry is not a .usda";
                long c = cdAt;
                for (int i = 0; i < total; i++)
                {
                    int p = (int)c;
                    if (U32(b, p) != 0x02014b50) return "central header missing";
                    int nl = U16(b, p + 28), el = U16(b, p + 30), cl = U16(b, p + 32);
                    if (U16(b, p + 10) != 0) return "central entry compressed";
                    string name = Encoding.UTF8.GetString(b, p + 46, nl);
                    if (name != names[i].Name || U32(b, p + 42) != names[i].At) return "central entry " + i + " does not match";
                    c = p + 46 + nl + el + cl;
                }
                if (c != eocd) return "central directory size is wrong";
                int u = (int)names[0].At;
                int unl = U16(b, u + 26), uel = U16(b, u + 28);
                var usda = Encoding.UTF8.GetString(b, u + 30 + unl + uel, (int)U32(b, u + 18));
                if (!usda.StartsWith("#usda 1.0", StringComparison.Ordinal) || !usda.Contains("metersPerUnit = 1") || !usda.Contains("upAxis = \"Y\""))
                    return "the .usda has no meters or no Y up";
                return null;
            }
            catch (Exception ex) { return "unreadable: " + ex.GetType().Name; }
        }

        // ------------------------------------------------------------------ names and folders

        /// <summary>
        /// stem, or "stem (2)", "stem (3)" ... : the first one for which no file with any of the extensions is there, so the
        /// .usdz and .glb of one save share a name and nothing is ever replaced.
        /// </summary>
        public static string FreeStem(string dir, string stem, IList<string> exts, Func<string, bool> exists = null)
        {
            exists = exists ?? File.Exists;
            for (int n = 1; n < 10000; n++)
            {
                var s = n == 1 ? stem : stem + " (" + n + ")";
                if (!exts.Any(e => exists(Path.Combine(dir, s + e)))) return s;
            }
            throw new InvalidOperationException("Too many 3D files with the same name in the folder.");     // no folder here: this can reach the log
        }

        /// <summary>True when <paramref name="path"/> is inside <paramref name="root"/> (never above or beside it).</summary>
        public static bool Inside(string root, string path)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(path)) return false;
            var r = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var p = Path.GetFullPath(path);
            return p.StartsWith(r, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>&lt;orders root&gt;\&lt;order&gt;\proofs\3D (the order's name made safe, as the proofs folder is).</summary>
        public static string ArFolder(string ordersRoot, string order)
            => Path.Combine(ordersRoot, ProofService.SafeName(order), "proofs", "3D");

        /// <summary>Writes the bytes to dir\name through a .part file, then moves it in: an existing file is never replaced.</summary>
        public static string WriteNew(string dir, string name, byte[] bytes)
        {
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, name);
            if (!Inside(dir, file)) throw new InvalidOperationException("The file name is not usable.");     // no name here: this can reach the log
            if (File.Exists(file)) throw new IOException(name + " is already there.");
            var part = file + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part";
            try
            {
                File.WriteAllBytes(part, bytes);
                File.Move(part, file);          // throws when the name was taken meanwhile: never replaced
            }
            finally { try { if (File.Exists(part)) File.Delete(part); } catch { } }
            return file;
        }

        /// <summary>Writes the AR pair (stem.usdz, then stem.glb) with WriteNew. When the .glb cannot be written, the .usdz this
        /// call just wrote is deleted again, so a failed Make AR file never leaves half a pair; the error is then thrown.</summary>
        public static (string Usdz, string Glb) WritePair(string dir, string stem, byte[] usdz, byte[] glb)
        {
            string fu = null;
            try
            {
                fu = WriteNew(dir, stem + ".usdz", usdz);
                var fg = WriteNew(dir, stem + ".glb", glb);
                return (fu, fg);
            }
            catch
            {
                if (fu != null)     // only the file this call made: WriteNew never takes a name that is already there
                {
                    // no file name in the log: it can carry the order number and the stone's name (review 2026-12-10)
                    try { File.Delete(fu); Log.Write("3d proof: the .usdz was taken back, its .glb was not written"); }
                    catch (Exception ex) { Log.Write("3d proof: the lone .usdz could not be taken back: " + ex.GetType().Name); }
                }
                throw;
            }
        }

        // ------------------------------------------------------------------ the picture's proof

        /// <summary>A new proof version, as DeepCarve Orders numbers it: one more than the highest saved here or known on the order.</summary>
        public static int NextVersion(IDictionary<string, int> saved, string order, int known)
        {
            int s = 0;
            if (saved != null && order != null) saved.TryGetValue(order, out s);
            return Math.Max(Math.Max(s, known), 0) + 1;
        }

        /// <summary>The order's pieces (the picture is for the whole order); empty when the order is not known.</summary>
        public static List<int> PictureItems(OrderSummary order)
            => (order?.Items ?? new List<LineItem>()).Select(i => i.ItemNumber).Where(n => n > 0).Distinct().OrderBy(n => n).ToList();

        /// <summary>The steps of saving the picture as a proof, the same calls in the same order as Make proof (WebBridge
        /// submitProof). Given as functions so the self-test runs them with stand-ins (no proofs.json, no upload).</summary>
        internal sealed class PictureSteps
        {
            public Func<ProofRecord> Save;                              // ProofService.CaptureFile + Save
            public Action<string> ProofSubmitted;                       // OrderTimer.ProofSubmitted (real orders)
            public Func<ProofRecord, Task<OrderSummary>> Record;        // client.RecordProofAsync
            public Action<OrderSummary> Remember;                       // ProofInfoBar.Remember
            public Func<ProofRecord, Task<ProofUploadOutcome>> Upload;  // ProofUploader.UploadAsync
        }

        /// <summary>The upload outcome when the proof could not be recorded on the order (nothing was uploaded).</summary>
        public const string NotRecorded = "the proof could not be recorded on the order on DeepCarve";

        /// <summary>Saves, records and uploads. A failed upload leaves the proof saved (ProofUploader never throws). As in Make
        /// proof (WebBridge submitProof), a record that fails stops before the upload: the proof stays saved here, nothing goes up.</summary>
        public static async Task<(ProofRecord Proof, OrderSummary Order, ProofUploadOutcome Upload)> SavePictureAsync(PictureSteps s)
        {
            var proof = s.Save();
            if (!proof.Sample) s.ProofSubmitted?.Invoke(proof.OrderId);
            OrderSummary order = null;
            try { order = s.Record == null ? null : await s.Record(proof); }
            catch (Exception ex)
            {
                Log.Write("3d proof: the proof was not recorded on the order, not uploaded: " + ex.Message);
                return (proof, null, new ProofUploadOutcome { Proof = proof, Ok = false, Message = NotRecorded });
            }
            if (order != null) s.Remember?.Invoke(order);
            var up = await s.Upload(proof);
            return (up?.Proof ?? proof, order, up);
        }

        /// <summary>The words after Save Picture.</summary>
        public static string SavedWords(ProofRecord p, ProofUploadOutcome up)
        {
            var name = Path.GetFileName(p?.FilePath ?? "");
            var said = "Saved as proof v" + (p?.Version ?? 0) + " (" + name + ").";
            if (up != null && up.Ok) return said + " Uploaded to DeepCarve (Design Proof).";
            if (up != null && up.HereOnly) return said + " Saved here only: " + (up.Message ?? "DeepCarve does not take this kind of file.");
            return said + " Not uploaded to DeepCarve" + (string.IsNullOrWhiteSpace(up?.Message) ? "." : ": " + up.Message.TrimEnd('.') + ".") +
                   " Upload it from DeepCarve Orders.";
        }
    }
}
