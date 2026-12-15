using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Connection
{
    /// <summary>
    /// The order's Documents in DeepCarve (the Documents panel of an order on deepcarve.online), where saved proofs
    /// go into the slot "Design Proof" and saved plot files into "Cut File". Observed on production, 2026-12-05
    /// (docs\DeepCarve_API_Map.md, "Order documents"):
    ///
    ///   GET  {api host}/api/order-detail/{order number}/documents        the slots ("types"), in groups
    ///   POST {api host}/api/order-detail/{order number}/documents/files  multipart: typeId, then file
    ///
    /// Everything here works without a network: it reads answers and builds requests, so it can be checked offline.
    /// The calls themselves are made by <see cref="SessionBridgeClient.UploadOrderDocumentAsync"/>.
    /// </summary>
    public static class OrderDocuments
    {
        public const string DesignProof = "Design Proof";
        public const string CutFile = "Cut File";
        /// <summary>The 3D model of the approval (owner, 2026-12-15): a .glb from the 3D Proof's Make AR file. deepcarve.online
        /// has no such place yet (docs\DesignOnlineConnections.html (Google Doc "Connecting deepcarve.design and deepcarve.online")); until it has, the model goes into Design Proof.</summary>
        public const string Model3D = "3D Model";

        /// <summary>The site's upload box takes up to 25 MB.</summary>
        public const long MaxBytes = 25L * 1024 * 1024;

        /// <summary>The slot ids seen on production, used only when the slot list cannot be read.</summary>
        public static int? KnownId(string slotName)
        {
            if (string.Equals(slotName, DesignProof, StringComparison.OrdinalIgnoreCase)) return 20;
            if (string.Equals(slotName, CutFile, StringComparison.OrdinalIgnoreCase)) return 4;
            return null;
        }

        public static string DocumentsPath(string orderId) => "/api/order-detail/" + Uri.EscapeDataString((orderId ?? "").Trim()) + "/documents";
        public static string FilesPath(string orderId) => DocumentsPath(orderId) + "/files";

        // ---- the slot list -----------------------------------------------------------------------------

        /// <summary>
        /// The id of the slot named <paramref name="slotName"/> (case does not matter) in the answer of GET .../documents:
        /// { documents: { groups: [ { category, types: [ { id, name, key, ... } ] } ] } }. Upload slots have no key, so
        /// they are found by name: in the "Designs" group first, then in any group. Null when the answer cannot be read
        /// or has no slot of that name.
        /// </summary>
        public static int? FindTypeId(string body, string slotName)
        {
            if (string.IsNullOrWhiteSpace(slotName)) return null;
            JToken root;
            try { root = JToken.Parse(body ?? ""); } catch { return null; }
            var groups = (root?["documents"] as JObject)?["groups"] as JArray
                         ?? (root?["data"] as JObject)?["documents"]?["groups"] as JArray
                         ?? root?["groups"] as JArray;
            if (groups == null) return null;
            var want = slotName.Trim();
            int? Look(Func<JObject, bool> groupWanted)
            {
                foreach (var g in groups)
                {
                    if (!(g is JObject group) || !groupWanted(group)) continue;
                    if (!(group["types"] is JArray types)) continue;
                    foreach (var t in types)
                    {
                        if (!(t is JObject type)) continue;
                        var name = DeepCarveMapper.Str(type["name"]);
                        if (name == null || !string.Equals(name.Trim(), want, StringComparison.OrdinalIgnoreCase)) continue;
                        var id = type["id"];
                        if (id == null) continue;
                        if (id.Type == JTokenType.Integer) return (int)id;
                        if (int.TryParse(DeepCarveMapper.Str(id), System.Globalization.NumberStyles.Integer,
                                         System.Globalization.CultureInfo.InvariantCulture, out var n)) return n;
                    }
                }
                return null;
            }
            bool IsDesigns(JObject g) => string.Equals((DeepCarveMapper.Str(g["category"]) ?? "").Trim(), "Designs", StringComparison.OrdinalIgnoreCase);
            return Look(IsDesigns) ?? Look(g => !IsDesigns(g));
        }

        // ---- the upload request -----------------------------------------------------------------------

        /// <summary>The content type a browser sends for the file: its own list first, then the one Windows has for the
        /// extension, else application/octet-stream.</summary>
        public static string MimeOf(string path)
        {
            var ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".pdf": return "application/pdf";
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".webp": return "image/webp";
                case ".tif":
                case ".tiff": return "image/tiff";          // ceramic and etching pictures (Proofs\PictureService.cs)
                case ".bmp": return "image/bmp";
                case ".heic": return "image/heic";
                case ".svg": return "image/svg+xml";
                case ".glb": return "model/gltf-binary";
                case ".usdz": return "model/vnd.usdz+zip";
                case ".txt": return "text/plain";
                case ".doc": return "application/msword";
                case ".docx": return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
                case ".eps": return "application/postscript";
            }
            if (ext.Length > 1)
            {
                try
                {
                    using (var key = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(ext))
                    {
                        var ct = key?.GetValue("Content Type") as string;
                        if (!string.IsNullOrWhiteSpace(ct) && ct.IndexOf('/') > 0 && ct.IndexOfAny(new[] { '\r', '\n', ';' }) < 0) return ct.Trim();
                    }
                }
                catch { /* the default below */ }
            }
            return "application/octet-stream";
        }

        /// <summary>
        /// POST {url} as multipart/form-data with the fields typeId and file, in that order, the way the site's
        /// upload box sends them (names in quotes, the file name as given, the browser's content type).
        /// </summary>
        public static HttpRequestMessage BuildUploadRequest(string url, int typeId, byte[] bytes, string fileName, string mime)
        {
            var boundary = "----DeepCarveUpload" + Guid.NewGuid().ToString("N");
            var form = new MultipartFormDataContent(boundary);
            var id = new StringContent(typeId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            id.Headers.ContentType = null;
            id.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"typeId\"" };
            form.Add(id);
            var file = new ByteArrayContent(bytes ?? new byte[0]);
            // Content-Disposition first, then Content-Type: the order a browser writes them in
            file.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"file\"", FileName = "\"" + SafeFileName(fileName) + "\"" };
            file.Headers.ContentType = new MediaTypeHeaderValue(string.IsNullOrWhiteSpace(mime) ? "application/octet-stream" : mime);
            form.Add(file);
            form.Headers.Remove("Content-Type");
            form.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=" + boundary);
            return new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        }

        /// <summary>A file name that fits in the quoted header: no control or non-ASCII characters, quotes or backslashes.</summary>
        public static string SafeFileName(string fileName)
        {
            var name = string.IsNullOrWhiteSpace(fileName) ? "file" : fileName.Trim();
            return new string(Array.ConvertAll(name.ToCharArray(), c => c < ' ' || c > '~' || c == '"' || c == '\\' ? '_' : c));
        }

        // ---- the answer -------------------------------------------------------------------------------

        private static readonly Regex FormatWords = new Regex(
            @"\b(format|file type|extension|mime|unsupported|not allowed|invalid file|FILE_NOT_ALLOWED)", RegexOptions.IgnoreCase);

        /// <summary>
        /// What an answer to the upload means. 201 { file: { id, name } } is uploaded (the id is kept); a refusal of the
        /// file itself (422 FILE_NOT_ALLOWED, 415, or 400/422 that names the format) is "format", so the file is kept
        /// on this PC only ("Saved here only"); 413 is too big; 401 is a sign-in that ran out.
        /// </summary>
        public static ProofUploadResult MapResponse(int status, string body, string site = null)
        {
            var root = DeepCarveMapper.Parse(body) as JObject;
            bool refusedInBody = root != null && (IsFalse(root["success"]) || IsTrue(root["error"]));
            if (status >= 200 && status < 300 && !refusedInBody)
            {
                var file = root?["file"] as JObject ?? (root?["data"] as JObject)?["file"] as JObject ?? root?["data"] as JObject;
                return new ProofUploadResult
                {
                    Ok = true,
                    MediaId = file == null ? null : DeepCarveMapper.Str(file["id"]),
                    MediaUrl = file == null ? null : Https(DeepCarveMapper.Str(file["url"]))
                };
            }
            var said = DeepCarveMapper.Message(body);
            var code = root == null ? null : DeepCarveMapper.Str(root["code"]);
            var where = string.IsNullOrEmpty(site) ? "" : " (" + site + ")";
            string Said() => status + (said == null ? "" : ": " + said.TrimEnd('.'));
            if (status == 401)
                return ProofUploadResult.Fail("notSignedIn", "The DeepCarve sign-in has run out. Sign in again.");
            if (status == 413)
                return ProofUploadResult.Fail("tooBig", "DeepCarve says the file is too large (" + Said() + "). DeepCarve takes files up to 25 MB.");
            bool format = status == 415
                || string.Equals(code, "FILE_NOT_ALLOWED", StringComparison.OrdinalIgnoreCase)
                || ((status == 400 || status == 422) && ((said != null && FormatWords.IsMatch(said)) || (code != null && FormatWords.IsMatch(code))));
            if (format)
                return ProofUploadResult.Fail("format", "DeepCarve does not take this file (" + Said() + ").");
            if (status == 403)
                return ProofUploadResult.Fail("refused", "DeepCarve does not let this account add documents to this order (" + Said() + ").");
            if (status == 404)
                return ProofUploadResult.Fail("noOrder", "DeepCarve did not find this order" + where + " (" + Said() + ").");
            return ProofUploadResult.Fail("refused", "DeepCarve refused the file (" + Said() + ").");
        }

        private static bool IsFalse(JToken t) => t != null && t.Type == JTokenType.Boolean && !(bool)t;
        private static bool IsTrue(JToken t) => t != null && t.Type == JTokenType.Boolean && (bool)t;
        private static string Https(string url)
            => url != null && Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? url : null;

        // ---- SVG files: a clean copy for the upload --------------------------------------------------------

        /// <summary>What <see cref="CleanSvgCopy"/> made.</summary>
        public sealed class SvgCopy
        {
            /// <summary>The clean copy to upload (in a folder of its own under %TEMP%), or null: upload the file as it is.</summary>
            public string Path { get; set; }
            /// <summary>The folder the copy is in, to delete after the upload.</summary>
            public string Folder { get; set; }
            /// <summary>False when the file could not be read as XML: it goes up as it is and DeepCarve judges it.</summary>
            public bool Parsed { get; set; }
            /// <summary>Pictures (&lt;image&gt;) left out of the copy.</summary>
            public int PicturesLeftOut { get; set; }
            /// <summary>Everything that was taken out, counted by kind ("script", "image", "onload", "href" ...), for the log.</summary>
            public Dictionary<string, int> Removed { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly HashSet<string> DroppedElements = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "script", "foreignObject", "image", "iframe", "embed", "object", "audio", "video", "handler", "listener"
        };
        private static readonly Regex OuterUrl = new Regex(@"url\(\s*(?!['""]?\s*#)[^)]*\)", RegexOptions.IgnoreCase);
        private static readonly Regex CssImport = new Regex(@"@import[^;]*;?", RegexOptions.IgnoreCase);

        /// <summary>
        /// DeepCarve refuses an SVG with scripts, embedded content or external links, and CorelDRAW's SVG export links or
        /// embeds its bitmaps (an &lt;image&gt; pointing at a "..._Images\" folder, or a data: address). For the upload
        /// only, this writes a clean copy: without &lt;script&gt;, &lt;foreignObject&gt; and &lt;image&gt; (and other
        /// embedding elements), without on... event attributes, without any href that is not a '#id' in the same file,
        /// without CSS url(...) that points outside the file and @import. The saved file is only read. The XML is read
        /// with DTDs ignored and nothing fetched from outside. A file that is not readable XML gives
        /// <c>Parsed = false</c> and no copy; a file with nothing to take out gives <c>Parsed = true</c> and no copy.
        /// </summary>
        public static SvgCopy CleanSvgCopy(string svgPath, string tempRoot = null)
        {
            var result = new SvgCopy();
            var doc = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Ignore,
                    XmlResolver = null,
                    IgnoreProcessingInstructions = false,
                    MaxCharactersFromEntities = 1024
                };
                using (var fs = new FileStream(svgPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = XmlReader.Create(fs, settings))
                    doc.Load(reader);
            }
            catch (Exception ex)
            {
                Log.Write("svg upload copy: not readable as XML, uploaded as it is: " + ex.GetType().Name);
                return result;
            }
            if (doc.DocumentElement == null) return result;
            result.Parsed = true;

            void Count(string what) => result.Removed[what] = (result.Removed.TryGetValue(what, out var n) ? n : 0) + 1;

            // CorelDRAW writes <!DOCTYPE svg PUBLIC ... "http://www.w3.org/.../svg11.dtd">, an outside address. Ignoring the
            // DTD drops it from the parsed file without a trace, so it is looked for in the text: a copy is then always made.
            if (HasDoctype(svgPath)) Count("doctype");

            // processing instructions that fetch something (xml-stylesheet ...); the XML declaration stays
            foreach (var pi in new List<XmlProcessingInstruction>(Nodes<XmlProcessingInstruction>(doc)))
            {
                pi.ParentNode?.RemoveChild(pi);
                Count("processing instruction");
            }

            var all = new List<XmlElement>();
            foreach (XmlNode n in doc.GetElementsByTagName("*")) if (n is XmlElement e) all.Add(e);
            foreach (var e in all)
            {
                if (e.ParentNode == null || !InDocument(e)) continue;       // inside an element already taken out
                if (DroppedElements.Contains(e.LocalName))
                {
                    if (string.Equals(e.LocalName, "image", StringComparison.OrdinalIgnoreCase)) result.PicturesLeftOut++;
                    Count(e.LocalName);
                    e.ParentNode.RemoveChild(e);
                    continue;
                }
                foreach (var a in new List<XmlAttribute>(Attrs(e)))
                {
                    var local = a.LocalName ?? "";
                    if (local.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                    {
                        e.Attributes.Remove(a); Count(local.ToLowerInvariant()); continue;
                    }
                    if (string.Equals(local, "href", StringComparison.OrdinalIgnoreCase) || string.Equals(local, "src", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!(a.Value ?? "").Trim().StartsWith("#", StringComparison.Ordinal))
                        {
                            e.Attributes.Remove(a); Count(local.ToLowerInvariant());
                            // a filter's picture (<feImage href="data:..." or a file>) is a picture left out too
                            if (string.Equals(e.LocalName, "feImage", StringComparison.OrdinalIgnoreCase)) result.PicturesLeftOut++;
                        }
                        continue;
                    }
                    if (string.Equals(local, "base", StringComparison.OrdinalIgnoreCase) && a.Prefix == "xml")
                    {
                        e.Attributes.Remove(a); Count("xml:base"); continue;     // can carry an outside address
                    }
                    if (local.Equals("xmlns", StringComparison.OrdinalIgnoreCase) || a.Prefix == "xmlns") continue;
                    var cleaned = CleanCss(a.Value);
                    if (cleaned != a.Value) { a.Value = cleaned; Count("url"); }
                }
                if (string.Equals(e.LocalName, "style", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (XmlNode c in e.ChildNodes)
                    {
                        if (!(c is XmlCharacterData text) || c is XmlComment) continue;
                        var cleaned = CleanCss(text.Data);
                        if (cleaned != text.Data) { text.Data = cleaned; Count("url"); }
                    }
                }
            }

            if (result.Removed.Count == 0) return result;                 // nothing to take out: the file goes up as it is

            var folder = Path.Combine(tempRoot ?? Path.Combine(Path.GetTempPath(), "DeepCarve"), "upload-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                var copy = Path.Combine(folder, Path.GetFileName(svgPath));
                var ws = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false, NewLineHandling = NewLineHandling.None };
                using (var w = XmlWriter.Create(copy, ws)) doc.Save(w);
                result.Path = copy;
                result.Folder = folder;
            }
            catch (Exception ex)
            {
                Log.Write("svg upload copy: not written, uploaded as it is: " + ex.Message);
                DeleteFolder(folder);
                result.Path = null; result.Folder = null;
            }
            return result;
        }

        private static string CleanCss(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            if (value.IndexOf("url(", StringComparison.OrdinalIgnoreCase) < 0 && value.IndexOf("@import", StringComparison.OrdinalIgnoreCase) < 0) return value;
            return OuterUrl.Replace(CssImport.Replace(value, ""), "none");
        }

        /// <summary>True when the start of the file (first 4 KB, before the root element) has a DOCTYPE or ENTITY.</summary>
        private static bool HasDoctype(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8, true))
                {
                    var buf = new char[4096];
                    int n = sr.ReadBlock(buf, 0, buf.Length);
                    var head = new string(buf, 0, n);
                    return head.IndexOf("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) >= 0
                        || head.IndexOf("<!ENTITY", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        private static bool InDocument(XmlNode n)
        {
            for (var p = n; p != null; p = p.ParentNode) if (p is XmlDocument) return true;
            return false;
        }

        private static IEnumerable<XmlAttribute> Attrs(XmlElement e)
        {
            foreach (XmlAttribute a in e.Attributes) yield return a;
        }

        private static IEnumerable<T> Nodes<T>(XmlNode root) where T : XmlNode
        {
            foreach (XmlNode c in root.ChildNodes)
            {
                if (c is T t) yield return t;
                foreach (var d in Nodes<T>(c)) yield return d;
            }
        }

        /// <summary>Deletes a copy's folder (best effort).</summary>
        public static void DeleteFolder(string folder)
        {
            try { if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch { /* best effort: it is in %TEMP% */ }
        }
    }
}
