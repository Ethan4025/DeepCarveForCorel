using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proofs
{
    /// <summary>
    /// The local documents folder: a second copy of every proof and plot file the add-on and DeepCarve Files save,
    /// and of any file downloaded from DeepCarve, kept by order and piece:
    ///
    ///   &lt;folder&gt;\&lt;order number&gt;\Piece 2\0002-26-0052-v1-item2.pdf
    ///   &lt;folder&gt;\&lt;order number&gt;\Whole order\0002-26-0052-v1.pdf
    ///   &lt;folder&gt;\&lt;order number&gt;\Pieces 1-2\0002-26-0052-v2-item1-2.png
    ///
    /// The folder is a setting: "files.local-folder" in CorelDRAW (Settings, per PC), and DeepCarve Files' own
    /// setting (files.json), which falls back to the CorelDRAW one. Empty: Documents\DeepCarve\Files. It may be on
    /// another drive or a network location. An existing file is never replaced: a different file with the same name gets " (2)", " (3)" ...
    ///
    /// The copy is kept whatever DeepCarve does with the upload. When DeepCarve refuses the file's format the proof
    /// is "Saved here only": it stays in this folder (and in the order's folder), and the page says why.
    /// </summary>
    public static class LocalFiles
    {
        public const string SettingKey = "files.local-folder";

        /// <summary>DeepCarve Files sets this to read its own setting (null or empty: the CorelDRAW setting, then the default).</summary>
        public static Func<string> OwnSetting;

        public static string DefaultFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DeepCarve", "Files");

        /// <summary>The CorelDRAW add-on's value of the setting ("" when none). In DeepCarve Files it is read from this
        /// PC's tools.json each time (CorelDRAW may have changed it meanwhile); it is never written from there.</summary>
        public static string AddonSetting
        {
            get
            {
                try
                {
                    if (OwnSetting == null) return (ToolSettings.Text(SettingKey) ?? "").Trim();
                    if (!File.Exists(ToolSettings.FilePath)) return "";
                    var t = JObject.Parse(File.ReadAllText(ToolSettings.FilePath))[SettingKey];
                    return t != null && t.Type == JTokenType.String ? ((string)t ?? "").Trim() : "";
                }
                catch (Exception ex) { Log.Write("local files: setting not read: " + ex.Message); return ""; }
            }
        }

        /// <summary>The folder in use now: the one set (when it can be used) or the default. Not created.</summary>
        public static string Folder
        {
            get
            {
                string set = null;
                try { set = OwnSetting?.Invoke(); } catch { /* the next one */ }
                if (string.IsNullOrWhiteSpace(set)) set = AddonSetting;
                if (string.IsNullOrWhiteSpace(set)) return DefaultFolder;
                var full = FullFolder(set, out var problem);
                if (full != null) return full;
                Log.Write("local files: the folder set is not used (" + problem + "); the default is used");
                return DefaultFolder;
            }
        }

        /// <summary>A whole folder name (drive or network) made full; null with the reason when it cannot be used.</summary>
        public static string FullFolder(string typed, out string problem)
        {
            problem = null;
            var t = (typed ?? "").Trim().Trim('"').Trim();
            if (t.Length == 0) { problem = "No folder was given."; return null; }
            try { t = Environment.ExpandEnvironmentVariables(t); } catch { /* as typed */ }
            if (!DeepCarve.Shared.ShopSetupFile.IsWholeFolderName(t))
            { problem = @"Use a whole folder name, like D:\DeepCarve Files or \\server\shop\DeepCarve Files."; return null; }
            string full;
            try { full = Path.GetFullPath(t); }
            catch { problem = "\"" + typed + "\" is not a folder name."; return null; }
            return full;
        }

        /// <summary>Makes the folder when needed and checks a file can be written there; null when it can, else the reason in plain words.</summary>
        public static string CheckWritable(string folder)
        {
            // A network folder that is offline can keep Windows waiting for a minute; the check is called while a proof
            // is saved in CorelDRAW and when Settings opens, so it gives up after a few seconds instead of freezing.
            if (string.IsNullOrWhiteSpace(folder)) return "No folder was given.";
            var check = Task.Run(() => CheckWritableNow(folder));
            if (!check.Wait(TimeSpan.FromSeconds(8)))
            {
                Log.Write("local files: the folder did not answer within 8 seconds");
                return "This folder can't be reached. Check that the drive or network location is connected.";
            }
            return check.Result;
        }

        private static string CheckWritableNow(string folder)
        {
            try { Directory.CreateDirectory(folder); }
            catch (UnauthorizedAccessException) { return "Windows does not allow making this folder. Choose another folder."; }
            catch (Exception) { return "This folder can't be reached. Check that the drive or network location is connected."; }
            var probe = Path.Combine(folder, ".deepcarve-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            try { File.WriteAllText(probe, ""); File.Delete(probe); return null; }
            catch (Exception)
            {
                try { if (File.Exists(probe)) File.Delete(probe); } catch { /* left behind: hidden name, 0 bytes */ }
                return "DeepCarve can't save in this folder. Ask for permission to change files there, or choose another folder.";
            }
        }

        // ---- where a piece's files go -----------------------------------------------------------------

        /// <summary>"Piece 2", "Pieces 1-2" or "Whole order".</summary>
        public static string PieceFolderName(IEnumerable<int> items, bool wholeOrder)
        {
            var list = (items ?? Enumerable.Empty<int>()).Distinct().OrderBy(n => n).ToList();
            if (wholeOrder || list.Count == 0) return "Whole order";
            return list.Count == 1 ? "Piece " + list[0] : "Pieces " + string.Join("-", list);
        }

        public static string PieceFolder(string orderId, string pieceFolderName)
            => Path.Combine(Folder, ProofService.SafeName(orderId ?? "No order"), pieceFolderName);

        public static string FolderOf(ProofRecord p) => PieceFolder(p.OrderId, PieceFolderName(p.ItemNumbers, p.WholeOrder));
        public static string FolderOf(PlotRecord p) => PieceFolder(p.OrderId, PieceFolderName(new[] { p.ItemNumber }, false));

        /// <summary>
        /// Copies a saved file into the piece's folder and returns the copy (the same file when it is already there).
        /// Never throws and never replaces a file: null, with the reason, when it could not be copied.
        /// </summary>
        public static string Keep(string source, string pieceFolder, out string problem)
        {
            problem = null;
            try
            {
                if (string.IsNullOrEmpty(source) || !File.Exists(source)) { problem = "The file is not on this PC."; return null; }
                var bad = CheckWritable(pieceFolder);
                if (bad != null) { problem = bad; return null; }
                var name = Path.GetFileName(source);
                var dest = Path.Combine(pieceFolder, name);
                if (string.Equals(Path.GetFullPath(dest), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)) return dest;
                for (int n = 2; File.Exists(dest); n++)
                {
                    if (SameFile(source, dest)) return dest;
                    dest = Path.Combine(pieceFolder, Path.GetFileNameWithoutExtension(name) + " (" + n + ")" + Path.GetExtension(name));
                    if (n > 500) { problem = "Too many files with this name in " + pieceFolder + "."; return null; }
                }
                var tmp = dest + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                try
                {
                    File.Copy(source, tmp, false);
                    File.Move(tmp, dest);
                }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best effort */ } }
                return dest;
            }
            catch (Exception ex)
            {
                problem = ex is UnauthorizedAccessException ? "Windows does not allow saving in the local documents folder." : ex.Message;
                Log.Write("local files: not copied: " + problem);
                return null;
            }
        }

        private static bool SameFile(string a, string b)
        {
            try
            {
                var fa = new FileInfo(a); var fb = new FileInfo(b);
                if (fa.Length != fb.Length) return false;
                if (fa.Length > 200L * 1024 * 1024) return false;          // not read through: kept as another copy
                using (var sa = fa.OpenRead()) using (var sb = fb.OpenRead())
                {
                    var ba = new byte[81920]; var bb = new byte[81920];
                    while (true)
                    {
                        int ra = sa.Read(ba, 0, ba.Length), rb = ReadFull(sb, bb, ra);
                        if (ra != rb) return false;
                        if (ra == 0) return true;
                        for (int i = 0; i < ra; i++) if (ba[i] != bb[i]) return false;
                    }
                }
            }
            catch { return false; }
        }

        private static int ReadFull(Stream s, byte[] buf, int want)
        {
            int got = 0;
            while (got < want) { int r = s.Read(buf, got, want - got); if (r == 0) break; got += r; }
            return got;
        }

        /// <summary>The copy of a proof in the local folder, when there is one.</summary>
        public static string Find(ProofRecord p)
        {
            if (p == null) return null;
            if (!string.IsNullOrEmpty(p.LocalPath) && File.Exists(p.LocalPath)) return p.LocalPath;
            return Expected(FolderOf(p), p.FilePath);
        }

        /// <summary>The copy of a plot file in the local folder, when there is one.</summary>
        public static string Find(PlotRecord p)
        {
            if (p == null) return null;
            if (!string.IsNullOrEmpty(p.LocalPath) && File.Exists(p.LocalPath)) return p.LocalPath;
            return Expected(FolderOf(p), p.FilePath);
        }

        private static string Expected(string folder, string original)
        {
            if (string.IsNullOrEmpty(original)) return null;
            try
            {
                var same = Path.Combine(folder, Path.GetFileName(original));
                if (File.Exists(same)) return same;
                // downloaded from DeepCarve: the picture DeepCarve keeps, under the proof's own name
                var pic = Path.Combine(folder, Path.GetFileNameWithoutExtension(original) + ".png");
                if (File.Exists(pic)) return pic;
            }
            catch { /* not there */ }
            return null;
        }

        // ---- the file a piece's row stands for (drag out, open) ---------------------------------------

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

        /// <summary>
        /// The real file of a saved proof or plot file: the copy in the local folder first, else the file in the
        /// order's folder, else (a proof uploaded to DeepCarve that is no longer on this PC) the picture DeepCarve
        /// keeps, downloaded into the local folder. Throws with plain words when there is none.
        /// </summary>
        public static async Task<FileOut> ResolveAsync(ProofService proofs, string kind, string id)
        {
            if (string.IsNullOrEmpty(id)) throw new InvalidOperationException("No file was given.");
            if (kind == "picture")                     // a ceramic or etching picture: the order's folder, else the local copy
                return new FileOut { Path = PictureService.Default.FileOf(id, out _) };
            if (kind == "plot")
            {
                var p = proofs.ListPlots(null).FirstOrDefault(x => x.PlotId == id)
                        ?? throw new InvalidOperationException("That plot file is not in the saved list on this PC.");
                var local = Find(p);
                if (local != null) return new FileOut { Path = local };
                if (!string.IsNullOrEmpty(p.FilePath) && File.Exists(p.FilePath)) return new FileOut { Path = p.FilePath };
                throw new InvalidOperationException("The plot file is no longer on this PC: " + p.FilePath);
            }
            var r = proofs.Find(id) ?? throw new InvalidOperationException("That proof is not in the saved list on this PC.");
            var copy = Find(r);
            if (copy != null) return new FileOut { Path = copy };
            if (!string.IsNullOrEmpty(r.FilePath) && File.Exists(r.FilePath)) return new FileOut { Path = r.FilePath };
            if (string.IsNullOrEmpty(r.MediaUrl))
                throw new InvalidOperationException("The proof is no longer on this PC, and DeepCarve has no copy to download: " + r.FilePath);
            var got = await DownloadAsync(r.MediaUrl, FolderOf(r), Path.GetFileNameWithoutExtension(r.FilePath ?? "proof")).ConfigureAwait(true);
            return new FileOut { Path = got, Downloaded = true };
        }

        /// <summary>The result of <see cref="ResolveAsync"/>.</summary>
        public sealed class FileOut
        {
            public string Path { get; set; }
            public bool Downloaded { get; set; }
        }

        // ---- the stage tabs' files (owner, 2026-12-09) ---------------------------------------------------------

        /// <summary>The largest file a stage tab downloads (to open it or drag it out).</summary>
        public const long StageMaxBytes = 200L * 1024 * 1024;

        /// <summary>Where a stage tab keeps a downloaded file: the order's folder, "Stage files", the bucket.</summary>
        public static string StageFile(string orderId, string bucket, string fileName)
            => Path.Combine(PieceFolder(orderId, "Stage files"), SafeFileName(bucket, "Files"), SafeFileName(fileName, "file"));

        /// <summary>A name Windows takes for a file or folder: no path characters, no dots or spaces at the end, at most
        /// 120 characters (the extension kept).</summary>
        public static string SafeFileName(string name, string fallback)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string((name ?? "").Select(c => bad.Contains(c) || c < ' ' ? '_' : c).ToArray()).Trim().TrimEnd('.', ' ');
            if (s.Length == 0 || s.Trim('_', '.').Length == 0) s = fallback;
            if (s.Length > 120)
            {
                var ext = Path.GetExtension(s);
                if (ext.Length > 10) ext = "";
                s = s.Substring(0, 120 - ext.Length).TrimEnd('.', ' ') + ext;
            }
            return s;
        }

        /// <summary>
        /// Downloads a file of the order's documents into <paramref name="dest"/> (GET only). A copy already there is used
        /// again when its size is the size DeepCarve gives (or, with no size given, when it is newer than the file's date).
        /// A plain download first; when the site refuses it (401 or 403), again with the session's sign-in, only for an
        /// address of the session's own site (<see cref="Connection.DeepCarveSession.GetFileWithTokenAsync"/>). A file
        /// there that is not DeepCarve's (edited on this PC) is never written over: the download gets the next free name
        /// ("cut (2).cdr"). Gives the file's path and whether it was downloaded now. Throws with plain words.
        /// </summary>
        public static async Task<Tuple<string, bool>> DownloadAuthedAsync(Connection.DeepCarveSession session, string url, string dest, long? size, DateTime? changedUtc)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("DeepCarve gave no address to download this file from.");
            var folder = Path.GetDirectoryName(dest);
            var bad = CheckWritable(folder);
            if (bad != null) throw new InvalidOperationException(bad);
            // a copy that is DeepCarve's file: the name itself, or one downloaded beside it before ("cut (2).cdr")
            string free = null;
            for (int n = 1; n <= 50; n++)
            {
                var candidate = n == 1 ? dest : Numbered(dest, n);
                try
                {
                    if (!File.Exists(candidate)) { free = free ?? candidate; if (n > 1) break; continue; }
                    var fi = new FileInfo(candidate);
                    if (fi.Length > 0 && (size != null ? fi.Length == size.Value : changedUtc == null || fi.LastWriteTimeUtc >= changedUtc.Value))
                        return Tuple.Create(candidate, false);
                }
                catch { /* not this one */ }
            }
            // none: a new name when the file is there but not DeepCarve's (changed on this PC, or DeepCarve's was replaced):
            // a copy someone worked on here is never written over
            if (free == null) throw new InvalidOperationException("There are too many copies of " + Path.GetFileName(dest) + " in " + folder + ". Tidy the folder and try again.");
            if (!string.Equals(free, dest, StringComparison.OrdinalIgnoreCase))
                Log.Write("stage tabs: the local copy differs from DeepCarve's, the download gets another name");
            dest = free;
            byte[] bytes = null;
            try
            {
                int status;
                using (var res = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    status = (int)res.StatusCode;
                    if (res.IsSuccessStatusCode)
                    {
                        if (res.Content.Headers.ContentLength > StageMaxBytes) throw new InvalidOperationException("The file is too large to download here (over 200 MB).");
                        bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    }
                }
                if (bytes == null && (status == 401 || status == 403) && session != null)
                {
                    var authed = await session.GetFileWithTokenAsync(uri.ToString(), StageMaxBytes).ConfigureAwait(false);
                    status = authed.Item1;
                    bytes = authed.Item2;
                    if (bytes == null && authed.Item3 != null && Uri.TryCreate(authed.Item3, UriKind.Absolute, out var moved) && moved.Scheme == Uri.UriSchemeHttps)
                        using (var res = await Http.GetAsync(moved, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                        {
                            status = (int)res.StatusCode;
                            if (res.IsSuccessStatusCode) bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        }
                }
                if (bytes == null) throw new InvalidOperationException("DeepCarve did not give the file (" + status + ").");
            }
            catch (Connection.NotSignedInException) { throw new InvalidOperationException("Sign in to " + session.Site + " to download this file."); }
            catch (HttpRequestException) { throw new InvalidOperationException("DeepCarve could not be reached to download the file. Check the internet connection."); }
            catch (TaskCanceledException) { throw new InvalidOperationException("The download from DeepCarve took too long and was stopped."); }
            if (bytes.LongLength == 0) throw new InvalidOperationException("DeepCarve sent an empty file.");
            if (bytes.LongLength > StageMaxBytes) throw new InvalidOperationException("The file is too large to download here (over 200 MB).");
            Directory.CreateDirectory(folder);
            var tmp = dest + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                File.WriteAllBytes(tmp, bytes);
                File.Move(tmp, dest);                     // never over a file: dest was free (another program may just have made it)
            }
            catch (IOException ex) { throw new InvalidOperationException("The file could not be saved on this PC (" + ex.Message.TrimEnd('.') + "). Press Refresh and try again."); }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best effort */ } }
            Log.Write("stage tabs: downloaded a file of an order's documents into the local folder");
            return Tuple.Create(dest, true);
        }

        /// <summary>"C:\x\cut.cdr" with n 2 is "C:\x\cut (2).cdr": the name of another copy beside a file.</summary>
        public static string Numbered(string path, int n)
            => Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + " (" + n + ")" + Path.GetExtension(path));

        /// <summary>Downloads a picture DeepCarve keeps (a GET only) into the folder, under the given name.</summary>
        private static async Task<string> DownloadAsync(string url, string folder, string stem)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("DeepCarve's copy of this proof has no address that can be downloaded.");
            var bad = CheckWritable(folder);
            if (bad != null) throw new InvalidOperationException(bad);
            var ext = Path.GetExtension(uri.AbsolutePath);
            if (string.IsNullOrEmpty(ext) || ext.Length > 5) ext = ".png";
            if (string.IsNullOrWhiteSpace(stem)) stem = "proof";
            var dest = Path.Combine(folder, stem + ext);
            // downloaded before (the record is not changed by a download, and Find looks for .png only): use that copy
            // instead of downloading another " (2)" each time the row is dragged
            try { if (File.Exists(dest) && new FileInfo(dest).Length > 0) return dest; } catch { /* download it */ }
            for (int n = 2; File.Exists(dest); n++) dest = Path.Combine(folder, stem + " (" + n + ")" + ext);
            var tmp = dest + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                using (var res = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode)
                        throw new InvalidOperationException("DeepCarve's copy could not be downloaded (" + (int)res.StatusCode + ").");
                    using (var input = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = File.Create(tmp))
                        await input.CopyToAsync(output).ConfigureAwait(false);
                }
                if (new FileInfo(tmp).Length == 0) throw new InvalidOperationException("DeepCarve sent an empty file.");
                File.Move(tmp, dest);
                Log.Write("local files: downloaded a proof picture from DeepCarve into the local folder");
                return dest;
            }
            catch (HttpRequestException) { throw new InvalidOperationException("DeepCarve could not be reached to download the file. Check the internet connection."); }
            catch (TaskCanceledException) { throw new InvalidOperationException("The download from DeepCarve took too long and was stopped."); }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best effort */ } }
        }
    }
}
