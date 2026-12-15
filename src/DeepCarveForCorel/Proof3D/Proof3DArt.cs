using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Corel.Interop.VGCore;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// The face page designs for the 3D Proof (batch p3b, docs\Proof3D.md). Only when the user asks (Load Again, or
    /// DeepCarve &gt; 3D Proof): each face page's design is copied into a TEMPORARY document (as the Plot export does),
    /// saved there as a transparent PNG, and the temporary document is closed unsaved. The drawing is only read
    /// (ToolKit.Look: no undo step); its selection is put back if CorelDRAW moved it, and none of its pages is ever activated.
    /// Where the picture sits on the face is measured from the face OUTLINE on the face page (the shape SbFaces tagged
    /// <see cref="SbLinks.OutlineTag"/>): its box is the face's (0,0)-(w,h), in inches, y up, as the Shape Builder lays
    /// the face flat (sb-app.js facesSVG), so a moved page or outline still lines up.
    /// The PNGs are kept in Documents\DeepCarve\Temp\3D Proof\&lt;token&gt; and served read only to the 3D Proof page as
    /// https://dcart.local/p3art/&lt;token&gt;/&lt;n&gt;.png (<see cref="ArtFile"/>). The older folders are deleted
    /// at the next export and when the docker starts.
    /// The rules are pure functions (<see cref="NewestFaces"/>, <see cref="ArtPpi"/>, <see cref="ArtRect"/>,
    /// <see cref="PngSize"/>, <see cref="ArtFile"/>), checked by Proof3DSelfTest without CorelDRAW.
    /// </summary>
    internal static class Proof3DArt
    {
        /// <summary>
        /// The host the add-on serves its pictures from (owner, 2026-12-09: "the engraving is not shown"). It must NOT be
        /// deepcarve.local: WebView2 answers a host mapped to a folder (SetVirtualHostNameToFolderMapping) from that folder
        /// and never calls WebResourceRequested for it, so every /p3art/ and /fills/ picture there was a 404 and no face
        /// design ever reached the 3D view. dcart.local is mapped to no folder; the pictures come from another origin, so
        /// they are sent with <see cref="ArtHeaders"/> (CORS for the page) and the pages read them with crossOrigin set.
        /// sb-selftest.js checks this host is never mapped to a folder and is allowed in the pages' img-src.
        /// </summary>
        public const string ArtHost = "dcart.local";
        public const string ArtOrigin = "https://" + ArtHost;
        public const string UrlPrefix = ArtOrigin + "/p3art/";
        /// <summary>The page origin allowed to read the pictures (canvas and WebGL need CORS for another origin's picture).</summary>
        public const string AllowPage = "Access-Control-Allow-Origin: https://deepcarve.local";
        /// <summary>The headers of a face design picture (PNG, never kept by the browser).</summary>
        public const string ArtHeaders = "Content-Type: image/png\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n" + AllowPage;
        /// <summary>How far a face outline may be off the size saved in the page's mark (inches).</summary>
        public const double SizeTol = 0.02;
        /// <summary>The most face pictures made in one go.</summary>
        public const int MaxFaces = 48;

        private static readonly Regex TokenRx = new Regex("^[0-9a-f]{8}$", RegexOptions.CultureInvariant);
        // a face's picture "n.png" and its carving mask "n.mask.png" (owner, 2026-12-09: the engraving carved in 3D)
        private static readonly Regex NameRx = new Regex("^[0-9]{1,3}(\\.mask)?\\.png$", RegexOptions.CultureInvariant);

        /// <summary>The 3D Proof's own pictures (its exports, cache and folders).</summary>
        public const string ForProof = "p3";
        /// <summary>The Shape Builder's own 3D view's pictures (owner, 2026-12-08: the face designs show on the builder's 3D stone).</summary>
        public const string ForBuilder = "sb";

        /// <summary>
        /// One caller's pictures (owner, 2026-12-08): the 3D Proof and the Shape Builder's own 3D view each keep the folders
        /// of their newest export and of the cached pictures it took (Live) and their own cache, so neither deletes the
        /// other's pictures. <see cref="Clean"/> keeps every folder any caller still uses; <see cref="Serve"/> serves them all.
        /// </summary>
        private sealed class Owner
        {
            public HashSet<string> Live = new HashSet<string>(StringComparer.Ordinal);
            public Dictionary<string, Cached> Cache = new Dictionary<string, Cached>(StringComparer.Ordinal);
            /// <summary>Design 2026-12-09: the folder of each face's picture made the old way on a click ("stone|key" -> token), kept
            /// while the page may still show it (each click makes one face only, so the others' folders must stay).</summary>
            public Dictionary<string, string> Pictures = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private static readonly Dictionary<string, Owner> _owners = new Dictionary<string, Owner>(StringComparer.Ordinal)
        {
            [ForProof] = new Owner(), [ForBuilder] = new Owner()
        };

        private static Owner OwnerOf(string who) => _owners.TryGetValue(who ?? ForProof, out var o) ? o : _owners[ForProof];

        /// <summary>Every folder some caller still uses (served, never cleaned).</summary>
        private static HashSet<string> AllLive() => new HashSet<string>(_owners.Values.SelectMany(o => o.Live), StringComparer.Ordinal);

        /// <summary>A face picture made before: its folder, file name and pixel size.</summary>
        internal sealed class Cached
        {
            public string Token, Name;
            public int Pw, Ph;
            /// <summary>The face's size it was made for, where the design sits on it, and whether it was made for carving.</summary>
            public double Ow, Oh;
            public double[] Rect;
            public bool Carve;
            /// <summary>The carving mask's file name in the same folder ("n.mask.png") and its classes, or null (shown flat).</summary>
            public string Mask;
            public Proof3DCarve.Ids Classes;
            /// <summary>The shape carving heatmaps on the design (ShapeCarve.HeatFor: { url, depth, at }), or null.</summary>
            public List<object> Heat;
        }

        // the face pictures made before, by ArtKey (round 14, owner 2026-12-08: the 3D Proof shows the face designs by
        // itself when the drawing changes, so only the faces whose design changed are made again): each caller's own, Owner

        /// <summary>True while <see cref="Export"/> runs (the 3D Proof docker ignores the drawing's events meanwhile).</summary>
        internal static volatile bool Exporting;

        /// <summary>Environment.TickCount when the last export ended (the docker waits a moment after it).</summary>
        internal static int ExportEnded;

        /// <summary>The cache key of a face picture: stone, face key and the face's own mark (Proof3DStone.FaceMarkOf). Pure.</summary>
        internal static string ArtKey(string stone, string key, string faceMark) => (stone ?? "") + "|" + (key ?? "") + "|" + (faceMark ?? "");

        /// <summary>
        /// A cached picture can stand for the face now (pure; Proof3DSelfTest): one was made for the same mark, at the same
        /// pixel size (the face or the design may have changed size without the mark seeing it, e.g. a resized outline).
        /// </summary>
        internal static bool Reuse(Cached c, int pw, int ph) => c != null && c.Pw == pw && c.Ph == ph && c.Token != null && c.Name != null;

        /// <summary>
        /// A cached picture can stand for the face now, keyed by the face's mark (pure; Proof3DSelfTest; owner 2026-12-09: an
        /// unchanged face is never measured again): made for the same face size (a resized outline changes it without the
        /// mark seeing it), with its place on the face known, and made with carving on or off as now.
        /// </summary>
        /// Review 2026-12-09: a picture made for carving whose mask failed is made again (the mask is tried again, and its
        /// "shown flat" note is said again), never kept.
        internal static bool Reuse(Cached c, double ow, double oh, bool carve)
            => c != null && c.Token != null && c.Name != null && c.Rect != null && c.Rect.Length == 4 && c.Carve == carve
               && !(c.Carve && (c.Mask == null || c.Classes == null))
               && Math.Abs(c.Ow - ow) <= SizeTol && Math.Abs(c.Oh - oh) <= SizeTol;

        // ------------------------------------------------------------------ pure rules

        /// <summary>One face page seen in the drawing: its page number (1 = first) and its mark.</summary>
        internal sealed class FaceSeen
        {
            public int Page;
            public string Stone, Key, Label;
            public double W, H;
        }

        /// <summary>
        /// The face pages of the given stones, one per stone and face key: the newest (last) page wins, as SbFaces does.
        /// Pages without a stone or key, and stones not asked for, are left out. In page order.
        /// </summary>
        public static List<FaceSeen> NewestFaces(IEnumerable<(int Page, JObject Mark)> pages, ICollection<string> stones)
        {
            var map = new Dictionary<string, FaceSeen>(StringComparer.Ordinal);
            foreach (var (page, m) in pages ?? Enumerable.Empty<(int, JObject)>())
            {
                if (m == null) continue;
                var stone = ((string)m["stone"] ?? "").Trim();
                var key = ((string)m["key"] ?? "").Trim();
                if (stone.Length == 0 || key.Length == 0) continue;
                if (stones != null && !stones.Contains(stone)) continue;
                var label = ((string)m["label"] ?? "").Trim();
                if (label.Length == 0) label = ((string)m["name"] ?? "").Trim();
                if (label.Length == 0) label = key;
                map[stone + "|" + key] = new FaceSeen
                {
                    Page = page, Stone = stone, Key = key, Label = label,
                    W = SbLinks.JNum(m["w"], double.NaN), H = SbLinks.JNum(m["h"], double.NaN)
                };
            }
            return map.Values.OrderBy(f => f.Page).ToList();
        }

        /// <summary>
        /// Pixels per inch for a face picture: up to 150, about 2048 pixels on the face's long side, never under 24; then
        /// lowered so the design's long side stays within 4096 pixels (a design much bigger than its face), never under 12.
        /// </summary>
        public static int ArtPpi(double faceW, double faceH, double designW, double designH)
        {
            double face = Math.Max(0.01, Math.Max(faceW, faceH));
            int ppi = (int)Math.Max(24, Math.Min(150, Math.Floor(2048 / face)));
            double design = Math.Max(designW, designH);
            if (design > 0 && design * ppi > 4096) ppi = (int)Math.Max(12, Math.Floor(4096 / design));
            return ppi;
        }

        /// <summary>The design's box on the face, from the outline's box and the design's box on the face page (inches, y up).</summary>
        public static double[] ArtRect(double ox, double oy, double dx, double dy, double dw, double dh)
            => new[] { Math.Round(dx - ox, 4), Math.Round(dy - oy, 4), Math.Round(dw, 4), Math.Round(dh, 4) };

        /// <summary>The outline still fits the face saved in the mark (within <see cref="SizeTol"/>); a missing mark size passes.</summary>
        public static bool Fits(double ow, double oh, double w, double h)
            => (double.IsNaN(w) || Math.Abs(ow - w) <= SizeTol) && (double.IsNaN(h) || Math.Abs(oh - h) <= SizeTol);

        /// <summary>
        /// The face's box { left, bottom, width, height } from the outline's sub-paths (each { left, bottom, right, top },
        /// in drawing order), or null when it no longer fits the face saved in the mark (w, h). The whole outline is tried
        /// first. The outline also holds the cuts of additions (sb-app.js facesSVG), and a notch cut may reach past the
        /// face edge: then the face is measured from the first sub-path's bottom-left (the face's first piece starts at
        /// the face's own bottom-left) with only the sub-paths inside the saved size, which must fill that size.
        /// </summary>
        public static double[] FaceBox(IList<double[]> subs, double w, double h)
        {
            if (subs == null || subs.Count == 0) return null;
            double[] Union(IEnumerable<double[]> list)
            {
                double l = double.MaxValue, b = double.MaxValue, r = double.MinValue, t = double.MinValue;
                foreach (var s in list) { l = Math.Min(l, s[0]); b = Math.Min(b, s[1]); r = Math.Max(r, s[2]); t = Math.Max(t, s[3]); }
                return l <= r && b <= t ? new[] { l, b, r - l, t - b } : null;
            }
            var all = Union(subs);
            if (all != null && Fits(all[2], all[3], w, h)) return all;
            if (double.IsNaN(w) || double.IsNaN(h) || subs.Count < 2) return null;
            double ox = subs[0][0], oy = subs[0][1];
            var inside = Union(subs.Where(s => s[0] >= ox - SizeTol && s[1] >= oy - SizeTol && s[2] <= ox + w + SizeTol && s[3] <= oy + h + SizeTol));
            if (inside == null || !Fits(inside[2], inside[3], w, h) || Math.Abs(inside[0] - ox) > SizeTol || Math.Abs(inside[1] - oy) > SizeTol) return null;
            return inside;
        }

        /// <summary>A PNG's width and height from its first 24 bytes (signature, IHDR), or null when it is not a PNG.</summary>
        public static int[] PngSize(byte[] head)
        {
            if (head == null || head.Length < 24) return null;
            byte[] sig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            for (int i = 0; i < 8; i++) if (head[i] != sig[i]) return null;
            if (head[12] != (byte)'I' || head[13] != (byte)'H' || head[14] != (byte)'D' || head[15] != (byte)'R') return null;
            long w = ((long)head[16] << 24) | ((long)head[17] << 16) | ((long)head[18] << 8) | head[19];
            long h = ((long)head[20] << 24) | ((long)head[21] << 16) | ((long)head[22] << 8) | head[23];
            if (w <= 0 || h <= 0 || w > int.MaxValue || h > int.MaxValue) return null;
            return new[] { (int)w, (int)h };
        }

        public static int[] PngSize(string file)
        {
            try
            {
                var buf = new byte[24];
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int at = 0, n;
                    while (at < 24 && (n = fs.Read(buf, at, 24 - at)) > 0) at += n;
                    if (at < 24) return null;
                }
                return PngSize(buf);
            }
            catch { return null; }
        }

        /// <summary>
        /// The file for a /p3art/ address: https://dcart.local/p3art/&lt;token&gt;/&lt;n&gt;.png under
        /// <paramref name="root"/>, only for the token given (the newest export); anything else gives null (not found).
        /// </summary>
        public static string ArtFile(string uri, string root, string token)
            => token == null ? null : ArtFileIn(uri, root, new[] { token });

        /// <summary>
        /// ArtFile for every folder still in use (round 14: the newest export's, and the older ones whose pictures it took
        /// from the cache). Anything else gives null (not found). Pure (Proof3DSelfTest).
        /// </summary>
        public static string ArtFileIn(string uri, string root, ICollection<string> tokens)
        {
            if (string.IsNullOrEmpty(uri) || string.IsNullOrEmpty(root) || tokens == null || tokens.Count == 0) return null;
            if (!uri.StartsWith(UrlPrefix, StringComparison.OrdinalIgnoreCase)) return null;
            var rest = uri.Substring(UrlPrefix.Length);
            int q = rest.IndexOfAny(new[] { '?', '#' });
            if (q >= 0) rest = rest.Substring(0, q);
            var parts = rest.Split('/');
            if (parts.Length != 2 || !TokenRx.IsMatch(parts[0]) || !tokens.Contains(parts[0]) || !NameRx.IsMatch(parts[1])) return null;
            return Path.Combine(root, parts[0], parts[1]);
        }

        // ------------------------------------------------------------------ the temp folder

        /// <summary>Documents\DeepCarve\Temp\3D Proof (not made).</summary>
        public static string Root
        {
            get { try { return ToolPaths.OwnPath("Temp\\3D Proof"); } catch { return null; } }
        }

        /// <summary>The file a /p3art/ address names, when it is the newest export's and is there; else null.</summary>
        public static string Serve(string uri)
        {
            var f = ArtFileIn(uri, Root, AllLive());
            return f != null && File.Exists(f) ? f : null;
        }

        /// <summary>
        /// Deletes the 3D Proof's temp folders except <paramref name="keep"/> (docker start: all of them, and the cache is
        /// forgotten). Folders the Shape Builder's 3D view still shows are kept (owner, 2026-12-08).
        /// </summary>
        public static void Clean(string keep = null) => Clean(keep == null ? new string[0] : new[] { keep }, ForProof);

        /// <summary>
        /// Deletes the temp folders not in <paramref name="keep"/> (every export keeps its own folder and the folders of
        /// the cached pictures it still uses), for one caller (<paramref name="who"/>: <see cref="ForProof"/> or
        /// <see cref="ForBuilder"/>): a folder another caller still uses is never deleted. A cached picture whose folder
        /// is gone is forgotten.
        /// </summary>
        public static void Clean(ICollection<string> keep, string who = ForProof)
        {
            keep = keep ?? new string[0];
            var me = OwnerOf(who);
            var others = _owners.Values.Where(o => o != me).Select(o => (ICollection<string>)o.Live).ToList();
            var root = Root;
            if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
                foreach (var name in Doomed(Directory.GetDirectories(root).Select(Path.GetFileName), keep, others))
                {
                    try { Directory.Delete(Path.Combine(root, name), true); } catch (Exception ex) { Log.Write("3d proof: an old temp folder was not deleted: " + ex.GetType().Name); }
                }
            me.Live = new HashSet<string>(me.Live.Where(keep.Contains), StringComparer.Ordinal);
            me.Cache = me.Cache.Where(kv => keep.Contains(kv.Value.Token)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
            me.Pictures = me.Pictures.Where(kv => keep.Contains(kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
        }

        /// <summary>
        /// The folders a caller keeps after an export (pure; Proof3DSelfTest): its new folder and its cached pictures'.
        /// With <see cref="KeepOf"/> the folders to delete are those in neither this list nor another caller's live folders.
        /// </summary>
        internal static HashSet<string> KeepOf(string token, IEnumerable<Cached> used)
            => new HashSet<string>((used ?? Enumerable.Empty<Cached>()).Select(c => c.Token).Where(t => t != null), StringComparer.Ordinal) { token };

        /// <summary>Which of <paramref name="folders"/> a caller's Clean deletes (pure; Proof3DSelfTest): not kept, not live for another caller.</summary>
        internal static List<string> Doomed(IEnumerable<string> folders, ICollection<string> keep, IEnumerable<ICollection<string>> otherLive)
        {
            var others = new HashSet<string>((otherLive ?? Enumerable.Empty<ICollection<string>>()).Where(x => x != null).SelectMany(x => x), StringComparer.Ordinal);
            return (folders ?? Enumerable.Empty<string>()).Where(f => TokenRx.IsMatch(f ?? "") && !(keep ?? new string[0]).Contains(f) && !others.Contains(f)).ToList();
        }

        // ------------------------------------------------------------------ serving the pictures (both dockers)

        private const long MaxArtBytes = 64L * 1024 * 1024;

        /// <summary>
        /// https://dcart.local/p3art/&lt;token&gt;/&lt;n&gt;.png : one face design picture still in use by the 3D Proof or the
        /// Shape Builder's 3D view, read only (moved here from Proof3DDocker.ServeArt so both dockers serve it, owner
        /// 2026-12-08). Anything else is 404, a method other than GET 405.
        /// </summary>
        internal static void Respond(Microsoft.Web.WebView2.Core.CoreWebView2WebResourceRequestedEventArgs e, Microsoft.Web.WebView2.Core.CoreWebView2Environment env, string uri)
        {
            try
            {
                if (!string.Equals(e.Request.Method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    e.Response = env.CreateWebResourceResponse(null, 405, "Method Not Allowed", "");
                    return;
                }
                var live = AllLive();
                // shape carving (owner 2026-12-15): a heatmap file, https://dcart.local/p3art/heat/<id>-<hash>.png
                var heatFile = ShapeCarvePure.FileIn(uri, UrlPrefix, ShapeCarve.FolderPath);
                var named = heatFile ?? ArtFileIn(uri, Root, live);
                var file = named != null && File.Exists(named) ? named : null;
                byte[] bytes = null;
                if (file != null)
                {
                    var info = new FileInfo(file);
                    if (info.Length > 0 && info.Length <= MaxArtBytes) bytes = File.ReadAllBytes(file);
                }
                // owner, 2026-12-09: whether the pictures are served at all is in the log, once per folder
                var token = TokenOf(uri);
                if (bytes != null) LogOnce(token, "served");
                else LogOnce(token, "not served (" + (named == null ? "not live" : file == null ? "file missing" : "empty or too big") + ")");
                e.Response = bytes == null
                    ? env.CreateWebResourceResponse(null, 404, "Not Found", AllowPage)
                    : env.CreateWebResourceResponse(new MemoryStream(bytes, false), 200, "OK", ArtHeaders);
            }
            catch (Exception ex)
            {
                Log.Write("3d proof: face picture not served: " + ex.Message);
                try { e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", ""); } catch { }
            }
        }

        private static readonly HashSet<string> _logged = new HashSet<string>(StringComparer.Ordinal);

        // one log line per folder and outcome ("p3art served 1a2b3c4d", "p3art not served (not live) 1a2b3c4d")
        private static void LogOnce(string token, string what)
        {
            lock (_logged)
            {
                if (_logged.Count > 500) _logged.Clear();
                if (!_logged.Add((token ?? "?") + "|" + what)) return;
            }
            Log.Write("p3art " + what + " " + (token ?? "(bad address)"));
        }

        /// <summary>The folder token of a /p3art/ address (8 hex digits), or null. Pure.</summary>
        internal static string TokenOf(string uri)
        {
            if (string.IsNullOrEmpty(uri) || !uri.StartsWith(UrlPrefix, StringComparison.OrdinalIgnoreCase)) return null;
            var rest = uri.Substring(UrlPrefix.Length);
            int slash = rest.IndexOf('/');
            var t = slash < 0 ? rest : rest.Substring(0, slash);
            return TokenRx.IsMatch(t) ? t : null;
        }

        /// <summary>
        /// Why a face page's design is not made into a picture (owner, 2026-12-09: "I do not have a note"), or null when it
        /// is made. Pure (Proof3DSelfTest): no design on the page, or a design with no size (dw/dh: its box, NaN when not
        /// measured yet; count: its shapes, -1 when not read yet).
        /// </summary>
        internal static string SkipReason(bool hasDesign, int count, double dw, double dh)
        {
            if (!hasDesign || count == 0) return "has no design";
            if (!double.IsNaN(dw) && !double.IsNaN(dh) && (dw <= 0.001 || dh <= 0.001)) return "design has no size";
            return null;
        }

        // ------------------------------------------------------------------ the drawing (read only)

        /// <summary>Every face page of the given stones (the newest per face). Call inside ToolKit.Look.</summary>
        public static List<(FaceSeen Face, Page Page)> FacePages(Document d, ICollection<string> stones)
        {
            var seen = new List<(int, JObject)>();
            var byIndex = new Dictionary<int, Page>();
            int count = 0;
            try { count = d.Pages.Count; } catch { }
            for (int i = 1; i <= count; i++)
            {
                Page p;
                try { p = d.Pages[i]; } catch { continue; }
                var m = SbLinks.Mark(p);
                if (m == null) continue;
                seen.Add((i, m));
                byIndex[i] = p;
            }
            return NewestFaces(seen, stones).Select(f => (f, byIndex[f.Page])).ToList();
        }

        /// <summary>The face outline on a face page: the shape tagged as the outline, else the biggest shape tagged with the face key.</summary>
        internal static Shape Outline(Page p, string key)
        {
            Shape best = null; double area = -1;
            foreach (Shape s in p.Shapes)
            {
                try
                {
                    if (ToolKit.GetTag(s, SbLinks.OutlineTag) != null && ToolKit.GetTag(s, SbFaces.Tag) == key) return s;
                    if (ToolKit.GetTag(s, SbFaces.Tag) != key || ToolKit.IsGroup(s)) continue;
                    s.GetBoundingBox(out _, out _, out var w, out var h);
                    if (w * h > area) { area = w * h; best = s; }
                }
                catch { }
            }
            return best;
        }

        /// <summary>The outline's sub-path boxes { left, bottom, right, top } in drawing order; its whole box when it is not a curve.</summary>
        internal static List<double[]> Boxes(Shape outline)
        {
            var list = new List<double[]>();
            try
            {
                if (outline.Type == cdrShapeType.cdrCurveShape)
                {
                    var c = outline.Curve;
                    int count = c.SubPaths.Count;
                    for (int i = 1; i <= count; i++)
                    {
                        var r = c.SubPaths[i].BoundingBox;
                        list.Add(new[] { r.Left, r.Bottom, r.Right, r.Top });
                    }
                }
            }
            catch (Exception ex) { Log.Write("3d proof: a face outline's parts were not read: " + ex.Message); list.Clear(); }
            if (list.Count == 0)
            {
                outline.GetBoundingBox(out var x, out var y, out var w, out var h);
                list.Add(new[] { x, y, x + w, y + h });
            }
            return list;
        }

        /// <summary>The joined box (x, y, w, h; x/y = lower left, document units) of the design's shapes, each measured on
        /// its own with its outline (owner 2026-12-09: the ShapeRange box of an inactive page came back 0 x 0). An error is
        /// logged (its type and the shape's type, once per call), never swallowed.</summary>
        internal static double[] DesignBox(IList<Shape> design, string label = null)
        {
            double l = double.MaxValue, b = double.MaxValue, r = double.MinValue, t = double.MinValue;
            bool told = false;
            foreach (var s in design)
            {
                double x, y, w, h;
                try { s.GetBoundingBox(out x, out y, out w, out h, true); }
                catch (Exception ex)
                {
                    if (!told) { told = true; Log.Write("3d proof: a " + (label ?? "face") + " design shape was not measured (" + ex.GetType().Name + ", " + TypeOf(s) + ")"); }
                    try { x = s.LeftX; y = s.BottomY; w = s.SizeWidth; h = s.SizeHeight; } catch { continue; }
                }
                if (w <= 0 && h <= 0) continue;
                l = Math.Min(l, x); b = Math.Min(b, y); r = Math.Max(r, x + w); t = Math.Max(t, y + h);
            }
            return r < l ? new double[] { 0, 0, 0, 0 } : new[] { l, b, r - l, t - b };
        }

        /// <summary>The last way to measure: each shape's drawn curve (DisplayCurve), joined. A shape not read is said once.</summary>
        private static double[] CurveBox(IList<Shape> design, string label = null)
        {
            double l = double.MaxValue, b = double.MaxValue, r = double.MinValue, t = double.MinValue;
            bool told = false;
            foreach (var s in design)
            {
                try
                {
                    var c = s.DisplayCurve;
                    if (c == null) continue;
                    var box = c.BoundingBox;
                    if (box.Width <= 0 && box.Height <= 0) continue;
                    l = Math.Min(l, box.Left); b = Math.Min(b, box.Bottom); r = Math.Max(r, box.Right); t = Math.Max(t, box.Top);
                }
                catch (Exception ex)
                {
                    if (!told) { told = true; Log.Write("3d proof: a " + (label ?? "face") + " design shape's drawn curve was not read (" + ex.GetType().Name + ", " + TypeOf(s) + ")"); }
                }
            }
            return r < l ? new double[] { 0, 0, 0, 0 } : new[] { l, b, r - l, t - b };
        }

        private static string TypeOf(Shape s) { try { return s.Type.ToString(); } catch { return "?"; } }

        /// <summary>The design on a face page (SbLinks: every unlocked shape that did not come from the builder).</summary>
        public static List<Shape> Design(Page p)
        {
            try { return SbLinks.FaceDesign(new SbLinks.Link { FacePage = p }); }
            catch (Exception ex) { Log.Write("3d proof: a face page's design was not read: " + ex.Message); return new List<Shape>(); }
        }

        /// <summary>
        /// faceArt: a PNG of each face page's design of the given stones, with where it sits on its face. Read only;
        /// the temporary documents are closed unsaved. { token, faces: [{ stone, key, label, url, rect: [x, y, w, h],
        /// face: [w, h], px: [w, h] }], notes }. Call inside ToolKit.Look.
        /// </summary>
        public static object Export(Document d, ICollection<string> stones)
            => Export(d, stones, true, null);

        /// <summary>
        /// Export with the round 14 review's choices: <paramref name="fresh"/> true makes every picture again (the user's
        /// click); false keeps the picture of a face whose mark and pixel size did not change (the automatic reload).
        /// <paramref name="marks"/>: the face marks already read for these stones (null: read here).
        /// </summary>
        public static object Export(Document d, ICollection<string> stones, bool fresh, List<Proof3DStone.FaceMark> marks)
            => Export(d, stones, fresh, marks, ForProof);

        /// <summary>Export for one caller (<paramref name="who"/>: <see cref="ForProof"/> or <see cref="ForBuilder"/>, owner
        /// 2026-12-08): its own cache and folders, so the 3D Proof and the Shape Builder's 3D view never delete each other's.
        /// <paramref name="method"/>: who asked, for the crash marker ("sb-auto", "sb-user" ...; Proof3DSteps).
        /// Crash review (owner 2026-12-09, CorelDRAW closed): never nested (an export already running answers { busy: true,
        /// wait: "busy" }), never activates a page of the user's drawing, and every CorelDRAW step leaves a crash marker.</summary>
        public static object Export(Document d, ICollection<string> stones, bool fresh, List<Proof3DStone.FaceMark> marks, string who, string method = null)
        {
            // a message pump inside ExportBitmap or CreateDocumentFrom could bring another request here: never nested
            if (Exporting) return new { busy = true, wait = "busy" };
            var me = OwnerOf(who);
            var token = Guid.NewGuid().ToString("N").Substring(0, 8);
            var root = Root;
            if (string.IsNullOrEmpty(root)) throw new ToolStop("The DeepCarve folder could not be found, so the face designs were not read.");
            var folder = ToolPaths.Own("Temp\\3D Proof\\" + token);
            me.Live.Add(token);
            // the cached pictures this export uses (round 14: a face whose design did not change is not made again)
            var used = new Dictionary<string, Cached>(StringComparer.Ordinal);
            // design 2026-12-09: a picture made the old way on a click (method "picture") keeps the other faces' pictures
            bool picture = method == "picture";
            var madeFor = new List<(string Face, string Token)>();

            var faces = new List<object>();
            var notes = new List<string>();
            // the selection is read once the crash marker is on (below: read-selection)
            ShapeRange selected = null;
            HashSet<int> before = null;
            int n = 0;
            // CorelDRAW's events are off while the temporary copies are made and closed (up to MaxFaces documents), and
            // the Shape Builder's automatic face link is held (SbLinks.Busy), so no listener of ours acts on them: no face
            // link on a document switch, no order time committed per closed copy. Both are put back in the finally, after
            // the selection is (ToolKit.Redraw turns the events back on).
            var app = ToolKit.App;
            bool wasBusy = SbLinks.Busy, eventsOff = false;
            SbLinks.Busy = true;
            Exporting = true;
            // crash review 2026-12-09: a marker left by a run CorelDRAW did not survive turns its step off first
            Proof3DSteps.Begin((who ?? ForProof) + "-" + (method ?? (fresh ? "fresh" : "auto")));
            notes.AddRange(Proof3DSteps.Notes());
            // crash review 2026-12-09 (0.1.5: CorelDRAW closed during an export, between two marked steps): every CorelDRAW
            // call of the export is a marked step now, the selection read and the clean-up in the finally too
            Proof3DSteps.Step("read-selection", "", () => { try { selected = d.SelectionRange; } catch { } before = Ids(selected); });
            Proof3DSteps.Step("events-off", "", () => { try { if (app != null && app.EventsEnabled) { app.EventsEnabled = false; eventsOff = true; } } catch { } });
            int shown = 0, made = 0, carved = 0;
            bool capped = false;
            // owner, 2026-12-09: lettering and panels carved into the stone by their type (Settings > Proofs > 3D carving);
            // off on this PC after CorelDRAW closed while making a mask (Proof3DSteps.SafeCarve)
            bool carveOn = Proof3DCarve.On && Proof3DSteps.On(Proof3DSteps.SafeCarve);
            bool shadowPass = Proof3DSteps.On(Proof3DSteps.SafeShadowPass);
            bool artOn = Proof3DSteps.On(Proof3DSteps.SafeArt);
            if (carveOn) Proof3DCarve.LogAssumptions();
            // owner, 2026-12-09 ("I do not have a note"): every face asked and every face skipped is said, never a silent skip
            var asked = new List<string>();
            var shownKeys = new List<string>();
            var skipped = new List<SkipNote>();
            var skipText = new List<string>();
            void Skip(FaceSeen f, string why)
            {
                skipped.Add(new SkipNote { key = f.Key, label = f.Label, reason = why });
                skipText.Add(f.Key + " (" + why + ")");
            }
            try
            {
                var allMarks = Proof3DSteps.Step("read-marks", "", () => marks ?? Proof3DStone.FaceMarks(d, stones));
                foreach (var fm in allMarks)
                {
                    var face = fm.Face; var page = fm.Page; var mark = fm.Mark;
                    asked.Add(face.Key);
                    var why = SkipReason(fm.HasDesign, -1, double.NaN, double.NaN);
                    if (why != null) { Skip(face, why); continue; }
                    // review, owner 2026-12-09: every face is still listed as asked (no break), only its picture is not made
                    if (shown >= MaxFaces)
                    {
                        if (!capped) { notes.Add("Only the first " + MaxFaces + " face designs are shown."); capped = true; }
                        skipText.Add(face.Key + " (over " + MaxFaces + ")");
                        continue;
                    }
                    // crash 2026-12-09 (0.1.4, no marker left): every read of the face page is a marked step too
                    var design = Proof3DSteps.Step("read-design", face.Key, () => Design(page));
                    why = SkipReason(true, design.Count, double.NaN, double.NaN);
                    if (why != null) { Skip(face, why); continue; }
                    var outline = Proof3DSteps.Step("read-outline", face.Key, () => Outline(page, face.Key));
                    if (outline == null) { skipText.Add(face.Key + " (no face outline)"); notes.Add("The " + face.Label + " page has no face outline, so its design is left off."); continue; }
                    var box = Proof3DSteps.Step("read-boxes", face.Key, () => FaceBox(Boxes(outline), face.W, face.H));
                    if (box == null)
                    {
                        skipText.Add(face.Key + " (page does not fit its face)");
                        notes.Add("The " + face.Label + " page no longer fits its face, so its design is left off. Update the face pages from the Shape Builder, then click Load Again.");
                        continue;
                    }
                    double ow = box[2], oh = box[3];
                    var artKey = ArtKey(face.Stone, face.Key, mark);
                    Cached art;
                    if (!fresh && me.Cache.TryGetValue(artKey, out var was) && Reuse(was, ow, oh, carveOn) && File.Exists(Path.Combine(root, was.Token, was.Name))
                        && (was.Mask == null || File.Exists(Path.Combine(root, was.Token, was.Mask))))
                    {
                        // the design did not change since its picture was made (its mark keys the cache): the same picture
                        // again, never measured again
                        art = was;
                        me.Live.Add(was.Token);
                    }
                    else if (!artOn)
                    {
                        // review 2026-12-09: CorelDRAW closed while making a picture the user asked for; on this PC no new
                        // picture is made (the note says so and where to turn it back on)
                        skipText.Add(face.Key + " (face pictures off on this PC)");
                        continue;
                    }
                    else
                    {
                        var name = (n + 1).ToString(CultureInfo.InvariantCulture) + ".png";
                        var maskName = carveOn ? (n + 1).ToString(CultureInfo.InvariantCulture) + ".mask.png" : null;
                        var file = Path.Combine(folder, name);
                        // owner 2026-12-09 ("a design with no size"): CorelDRAW gives every shape on a page that is not the
                        // page in front a size of 0 (no error), so the design is measured in its temporary copy (in front, its
                        // only page active). Crash review 2026-12-09: still 0 there, it is skipped with a note (ZeroSizeAction);
                        // the face page is never put in front from here
                        Captured cap = null;
                        bool wasActive = Proof3DSteps.Step("read-active", face.Key, () => IsActive(d, page));
                        // what the page itself says (read only): the log line below, and with the page in front the check
                        // that the design alone copied keeps its coordinates
                        // crash 2026-12-09: measuring shapes on a page that is not in front only ever gave 0 x 0 and is the suspect of the
                        // crash (the last call before it), so it is measured on the page only when the page is in front
                        double[] onPage = wasActive ? Proof3DSteps.Step("measure-page", face.Key, () => DesignBox(design, face.Label)) : null;
                        // owner test 2026-12-09 21:42 (CorelDRAW closed at "after-copy-outline|main.back|sb-picture", the same
                        // spot as the 21:02 crash): the design is never copied WITH its face outline any more, and never from a
                        // page that is not in front. The design alone is copied only when its place can be checked: its face
                        // page in front and the design measured there. Else no document is made at all, and the note says
                        // what to do (DeepCarve never switches the owner's page itself)
                        var why0 = OldWayRefusal(face.Label, wasActive, onPage);
                        if (why0 != null)
                        {
                            Log.Write("3d proof: the " + face.Label + " picture was not made the old way: " + (wasActive ? "its design did not measure on its page" : "its face page is not in front") + " (no temporary copy made)");
                            skipText.Add(face.Key + (wasActive ? " (design not measured on its page)" : " (face page not in front)"));
                            notes.Add(why0);
                            continue;
                        }
                        try
                        {
                            cap = Capture(d, page, design, face, box, ow, oh, file, maskName == null ? null : Path.Combine(folder, maskName), onPage, shadowPass);
                        }
                        catch (PlaceUnsure ex)
                        {
                            Log.Write("3d proof: the " + face.Label + " design was not placed: " + ex.Message);
                            skipText.Add(face.Key + " (place not sure)"); notes.Add("The " + face.Label + " design could not be placed on its face (details in the log), so it is left off.");
                            continue;
                        }
                        catch (Exception ex)
                        {
                            Log.Write("3d proof: the " + face.Label + " design was not exported: " + ex.GetType().Name + ": " + ex.Message);
                            skipText.Add(face.Key + " (picture not made)"); notes.Add("The " + face.Label + " design could not be made into a picture (details in the log), so it is left off.");
                            continue;
                        }
                        if (cap == null)
                        {
                            var zero = ZeroSizeAction(face.Label, wasActive, fresh);
                            Log.Write("3d proof: the " + face.Label + " design measured 0 x 0 in its temporary copy"
                                + " (" + design.Count + " shapes, first " + TypeOf(design[0]) + ", page active=" + (wasActive ? "yes" : "no") + "); " + zero.Action);
                            Skip(face, "design has no size");
                            notes.Add(zero.Note);
                            continue;
                        }
                        var got = PngSize(file);
                        if (got == null || Math.Abs(got[0] - cap.Pw) > 2 || Math.Abs(got[1] - cap.Ph) > 2)
                        {
                            Log.Write("3d proof: the " + face.Label + " picture is " + (got == null ? "not a PNG" : got[0] + "x" + got[1]) + ", not " + cap.Pw + "x" + cap.Ph);
                            skipText.Add(face.Key + " (picture not made)"); notes.Add("The " + face.Label + " design could not be made into a picture (details in the log), so it is left off.");
                            continue;
                        }
                        if (carveOn && cap.Classes == null) notes.Add("The " + face.Label + " design is shown flat (its carving could not be read).");
                        n++;
                        made++;
                        art = new Cached
                        {
                            Token = token, Name = name, Pw = cap.Pw, Ph = cap.Ph, Ow = ow, Oh = oh, Rect = cap.Rect, Carve = carveOn,
                            Mask = cap.Classes != null ? maskName : null, Classes = cap.Classes,
                            Heat = cap.Classes != null && cap.Heat != null && cap.Heat.Count > 0 ? cap.Heat : null
                        };
                    }
                    used[artKey] = art;
                    madeFor.Add((face.Stone + "|" + face.Key, art.Token));
                    if (art.Classes != null) carved++;
                    shown++;
                    shownKeys.Add(face.Key);
                    faces.Add(new
                    {
                        stone = face.Stone, key = face.Key, label = face.Label,
                        url = UrlPrefix + art.Token + "/" + art.Name,
                        rect = art.Rect,
                        face = new[] { Math.Round(ow, 4), Math.Round(oh, 4) },
                        px = new[] { art.Pw, art.Ph },
                        // owner, 2026-12-09: the design carved in (Proof3DCarve): its mask and its classes with today's depths
                        carve = art.Mask != null && art.Classes != null
                            ? new
                            {
                                mask = UrlPrefix + art.Token + "/" + art.Mask, classes = art.Classes.ForPage(Proof3DCarve.Depth),
                                // a band wrapped round the tablet: the face borders it carries on across, carved with no wall (B5 step 9)
                                open = art.Classes.Open.Count > 0 ? art.Classes.Open.ToArray() : null,
                                // shape carving (owner 2026-12-15): the heatmaps on the design, at in inches from the picture's lower left
                                heat = art.Heat
                            }
                            : null
                    });
                }
            }
            finally
            {
                // crash review 2026-12-09: the drawing is put in front only when another document is, and its page is
                // left as it is (nothing here changes it any more)
                try { Proof3DSteps.Step("front-again", "", () => FrontAgain(d)); } catch { }
                try
                {
                    Proof3DSteps.Step("selection-back", "", () =>
                    {
                        // put back when the selected shapes are not the same ones (not only when their number changed)
                        if (selected != null && before != null && !before.SetEquals(Ids(d.SelectionRange) ?? new HashSet<int>()))
                        {
                            if (before.Count == 0) d.ClearSelection(); else selected.CreateSelection();
                        }
                    });
                }
                catch { }
                // crash review 2026-12-09 (0.1.5): CorelDRAW's events come back on (and the screen is redrawn) while the face
                // link hold and Exporting are still set, so news of the export's own document and page switches that arrives
                // then is not taken for the owner's edit (no face link copy, no new picture look set off by the export itself)
                try
                {
                    Proof3DSteps.Step("events-on", "", () =>
                    {
                        if (eventsOff) ToolKit.Redraw();   // events back on, screen redrawn
                        else { try { app?.Refresh(); } catch { } try { app?.ActiveWindow?.Refresh(); } catch { } }
                    });
                }
                catch { }
                SbLinks.Busy = wasBusy;
                ExportEnded = Environment.TickCount;
                Exporting = false;
                Proof3DSteps.End();
            }
            // only the pictures this export shows are kept (the cache never grows past one drawing's faces), with their folders
            me.Cache = used;
            var keep = KeepOf(token, used.Values);
            if (picture)
            {
                foreach (var (fk, tk) in madeFor) me.Pictures[fk] = tk;
                keep.UnionWith(me.Pictures.Values);
            }
            try { Clean(keep, who); } catch (Exception ex) { Log.Write("3d proof: old face pictures not cleaned: " + ex.Message); }
            me.Live = keep;
            // nothing to show: each face skipped is said under the Shape Builder's 3D view (with a design shown, an empty face is
            // no news; the 3D Proof, which may show many stones with no design yet, has them in the log and in skipped)
            if (shown == 0 && who == ForBuilder)
                foreach (var s in skipped) notes.Add(SkipNoteText(s.label, s.reason));
            Log.Write((who == ForBuilder ? "shape builder 3d: " : "3d proof: ") + shown + " face design picture(s) shown, " + made + " made" + (shown > made ? ", " + (shown - made) + " unchanged" : "")
                + (carveOn ? ", " + carved + " carved" : ", carving off")
                + "; asked " + (asked.Count > 0 ? string.Join(",", asked) : "none")
                + "; shown " + (shownKeys.Count > 0 ? string.Join(",", shownKeys) : "none")
                + (skipText.Count > 0 ? "; skipped " + string.Join(", ", skipText) : "")
                + (notes.Count > 0 ? "; notes " + Log1(string.Join(" ", notes)) : ""));
            return new { token, faces, notes, asked, skipped };
        }

        /// <summary>A face skipped by Export: its key, label and why (SkipReason). Lower-case fields: sent to the page as they are.</summary>
        internal sealed class SkipNote { public string key, label, reason; }

        /// <summary>The note under the 3D view for a face skipped when no design is shown at all. Pure (Proof3DSelfTest).</summary>
        internal static string SkipNoteText(string label, string reason)
            => "The " + (string.IsNullOrEmpty(label) ? "face" : label) + " page " + (reason == "has no design" ? "has no design on it." : "has a design with no size.");

        // a note made safe for one log line, at most 300 characters
        private static string Log1(string s)
        {
            s = new string((s ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            return s.Length > 300 ? s.Substring(0, 300) + "…" : s;
        }

        // the selected shapes' StaticIDs (null when they could not be read)
        private static HashSet<int> Ids(ShapeRange r)
        {
            if (r == null) return null;
            try
            {
                var ids = new HashSet<int>();
                foreach (Shape s in r) ids.Add(s.StaticID);
                return ids;
            }
            catch { return null; }
        }

        // true when the page is the one in front of its document
        private static bool IsActive(Document d, Page p)
        {
            try { return d.ActivePage != null && p != null && d.ActivePage.Index == p.Index; } catch { return false; }
        }

        /// <summary>A face design made into its picture (and mask): where it sits on the face and its pixel size.</summary>
        internal sealed class Captured
        {
            public double[] Rect;
            public int Pw, Ph, Ppi;
            /// <summary>The mask's classes (Proof3DCarve), null when there is no mask (carving off, or it could not be made).</summary>
            public Proof3DCarve.Ids Classes;
            /// <summary>The design's size measured in the temporary copy (w, h; inches).</summary>
            public double[] Size;
            /// <summary>The shape carving heatmaps on the design (ShapeCarve.HeatFor), or null (none, or carving off).</summary>
            public List<object> Heat;
        }

        /// <summary>The design's copy could not be placed on its face for sure (the temporary page or its origin differs from
        /// the face page's, or the copy is not where the design is on its page). Since 2026-12-09 there is no second try with
        /// the face outline: the design is left off with a note.</summary>
        internal sealed class PlaceUnsure : Exception
        {
            public PlaceUnsure(string why) : base(why) { }
        }

        /// <summary>
        /// What Export does with a design that measures 0 x 0 in its temporary copy (pure; Proof3DStepsSelfTest). Owner,
        /// 2026-12-09 (CorelDRAW closed): the face page is NEVER put in front from here any more (that activated the user's
        /// pages from an automatic refresh); the design is skipped with a note that says what to do, whoever asked and
        /// whichever page is in front. -> ("skip", note).
        /// </summary>
        internal static (string Action, string Note) ZeroSizeAction(string label, bool pageInFront, bool user)
            => ("skip", "The " + (string.IsNullOrEmpty(label) ? "face" : label) + " design could not be measured; click Update with its face page in front.");

        /// <summary>
        /// Why the picture the old way is not made for a face, before any temporary document is made (pure; Proof3DSelfTest),
        /// or null to make it. Owner test 2026-12-09 21:42: CorelDRAW closed right after the design was copied WITH its face
        /// outline from a page that was not in front. Now the design alone is copied, and only when its place can be checked:
        /// its face page in front (<paramref name="pageInFront"/>) and the design measured there (<paramref name="onPage"/>:
        /// x, y, w, h). DeepCarve never puts the page in front itself; the note asks the owner to.
        /// </summary>
        internal static string OldWayRefusal(string label, bool pageInFront, double[] onPage)
        {
            var lab = string.IsNullOrEmpty(label) ? "face" : label;
            if (!pageInFront) return "The " + lab + " picture is made the old way only while its face page is in front: click the " + lab + " page tab in CorelDRAW, then click Make picture the old way again.";
            if (onPage == null || onPage.Length < 4 || !(onPage[2] > 0.001) || !(onPage[3] > 0.001))
                return "The " + lab + " design could not be measured on its page, so its picture was not made. Click Update, then try again.";
            return null;
        }

        /// <summary>
        /// The design ALONE copied into a temporary document (as PlotExport.OnCopy does) and saved as a transparent PNG of
        /// exactly pw x ph; with <paramref name="maskFile"/> its carving mask is made in the same copy (Proof3DCarve.Mask).
        /// Owner test 2026-12-09: never with the face outline any more (the copy with the outline closed CorelDRAW twice,
        /// marker "after-copy-outline"). Called only with its face page in front and the design measured there
        /// (<paramref name="pageDesign"/>, <see cref="OldWayRefusal"/>): the copy's box must be that box, and the temporary
        /// page must have the face page's size and drawing origin (<paramref name="pageBox"/>, the face box measured on the
        /// face page, places it). Every CorelDRAW call after the copy is a marked step of its own (tmp-unit, tmp-page,
        /// tmp-frame, tmp-shapes, measure, export ...). The copy is closed unsaved, its COM objects released first and none
        /// used after. -> null when the design still measures 0 x 0; throws <see cref="PlaceUnsure"/>.
        /// </summary>
        private static Captured Capture(Document doc, Page page, List<Shape> design, FaceSeen face, double[] pageBox, double ow, double oh,
            string file, string maskFile, double[] pageDesign, bool shadowPass)
        {
            var got = CaptureOnce(doc, page, design, face, pageBox, ow, oh, file, maskFile, pageDesign, shadowPass, out var unsure);
            if (unsure != null) throw new PlaceUnsure(unsure);
            return got;
        }

        // one copy of the design alone (unsure: why its place is not sure, nothing made)
        private static Captured CaptureOnce(Document doc, Page page, List<Shape> design, FaceSeen face, double[] pageBox, double ow, double oh,
            string file, string maskFile, double[] pageDesign, bool shadowPass, out string unsure)
        {
            unsure = null;
            var rel = new List<object>();
            T Keep<T>(T o) where T : class { if (o != null) rel.Add(o); return o; }
            var key = face.Key;
            // crash review 2026-12-09 (0.1.5): gathering the face page's shapes is a marked step too
            ShapeRange range = null;
            Proof3DSteps.Step("copy-prepare", key, () =>
            {
                range = ToolKit.App.CreateShapeRange();
                foreach (var s in design) range.Add(s);
            });
            Document tmp = null;
            string carvedFile = maskFile == null ? null : file + ".carved.png";
            string why = null;
            try
            {
                tmp = Proof3DSteps.Step("copy", key, () => range.CreateDocumentFrom(true));
                if (tmp == null) throw new InvalidOperationException("CorelDRAW made no temporary copy");
                var t = tmp;
                // owner test 2026-12-09: each call on the new copy is its own marked step now (the crash came in the unmarked
                // lines after the copy). Its unit is only set when it is not inches already (inside ToolKit.Look the drawing,
                // and so its copy, is in inches)
                Proof3DSteps.Step("tmp-unit", key, () => { if (t.Unit != cdrUnit.cdrInch) t.Unit = cdrUnit.cdrInch; });
                var tpage = Keep(Proof3DSteps.Step("tmp-page", key, () => t.ActivePage));
                if (tpage == null) throw new InvalidOperationException("the temporary copy has no page");
                // the design alone: its coordinates are the face page's only when the temporary page has the same size and the
                // same drawing origin
                why = Proof3DSteps.Step("tmp-frame", key, () => SameFrame(doc, page, t, tpage));
                if (why != null) return null;
                double ox = pageBox[0], oy = pageBox[1];
                ShapeRange all = null;
                var list = new List<Shape>();
                Proof3DSteps.Step("tmp-shapes", key, () =>
                {
                    all = Keep(tpage.Shapes.All());
                    foreach (Shape s in all) list.Add(Keep(s));
                });
                if (all == null || list.Count == 0) return null;
                double x = 0, y = 0, w = 0, h = 0;
                Proof3DSteps.Step("measure", key, () =>
                {
                    all.GetBoundingBox(out x, out y, out w, out h, true);
                    if (w <= 0.001 || h <= 0.001) { var b = DesignBox(list, face.Label); x = b[0]; y = b[1]; w = b[2]; h = b[3]; }
                    if (w <= 0.001 || h <= 0.001) { var b = CurveBox(list, face.Label); x = b[0]; y = b[1]; w = b[2]; h = b[3]; }
                });
                if (w <= 0.001 || h <= 0.001) return null;
                // the design's box on its page (in front) must be the copy's (else the frames differ)
                if (pageDesign == null || pageDesign.Length < 4 || Math.Abs(pageDesign[0] - x) > SizeTol || Math.Abs(pageDesign[1] - y) > SizeTol)
                {
                    why = "the copy is not where the design is on its page";
                    return null;
                }
                var rect = ArtRect(ox, oy, x, y, w, h);
                int ppi = ArtPpi(ow, oh, w, h);
                // shape carving (owner 2026-12-15): the carve areas, heatmaps and blast stages are never drawn on the stone (the
                // heatmap is carved instead, by the page); the frame keeps the picture's box when they lay at its edge
                List<object> heat = null;
                Proof3DSteps.Step("carve-parts", key, () =>
                {
                    var parts = new List<Shape>();
                    var leaves = new List<Shape>();
                    foreach (var s in list) leaves.AddRange(ToolKit.Leaves(s));
                    heat = ShapeCarve.HeatFor(leaves, x, y, 1, parts, UrlPrefix);
                    if (parts.Count == 0) return;
                    foreach (var p in parts) { try { p.Delete(); } catch (Exception ex) { Log.Write("3d carve: a shape carving part was not left off the " + face.Label + " picture (" + ex.GetType().Name + ")"); } }
                    var frame = Keep(t.ActiveLayer.CreateRectangle2(x, y, w, h));
                    frame.Fill.ApplyNoFill(); frame.Outline.SetNoOutline();
                    all = Keep(tpage.Shapes.All());
                });
                int pw = Math.Max(1, (int)Math.Round(w * ppi)), ph = Math.Max(1, (int)Math.Round(h * ppi));
                // the colour picture as drawn (with the sunk panels' shadows: the picture a design shown flat keeps)
                Proof3DSteps.Step("export", key, () => ExportPicture(t, all, file, pw, ph, ppi));
                Proof3DCarve.Ids classes = null;
                if (maskFile != null)
                {
                    try
                    {
                        // carving: the picture again without the drawn shadows (only when there are some, and only while that
                        // pass is on on this PC), then the mask; the carved picture takes the place of the first only when the
                        // mask was made
                        bool shadows = shadowPass && Proof3DSteps.Step("shadows", key, () => Proof3DCarve.Shadows(all).Count > 0);
                        if (shadows)
                        {
                            Proof3DSteps.Step("shadows", key, () =>
                            {
                                Proof3DCarve.DropShadows(all, face.Label);
                                var frame = Keep(t.ActiveLayer.CreateRectangle2(x, y, w, h));
                                frame.Fill.ApplyNoFill(); frame.Outline.SetNoOutline();
                            });
                            Proof3DSteps.Step("export-carved", key, () => ExportPicture(t, Keep(tpage.Shapes.All()), carvedFile, pw, ph, ppi));
                            var cg = PngSize(carvedFile);
                            if (cg == null || Math.Abs(cg[0] - pw) > 2 || Math.Abs(cg[1] - ph) > 2) throw new InvalidOperationException("the picture without its drawn shadows is not " + pw + "x" + ph);
                        }
                        classes = Proof3DCarve.Mask(tmp, x, y, w, h, maskFile, pw, ph, ppi, face.Label, key);
                        if (shadows) { File.Delete(file); File.Move(carvedFile, file); }
                    }
                    catch (Exception ex)
                    {
                        classes = null;
                        Log.Write("3d carve: the " + face.Label + " mask was not made (shown flat, with its drawn shadows): " + ex.GetType().Name + ": " + ex.Message);
                        try { if (File.Exists(maskFile)) File.Delete(maskFile); } catch { }
                    }
                }
                return new Captured { Rect = rect, Pw = pw, Ph = ph, Ppi = ppi, Classes = classes, Size = new[] { w, h }, Heat = maskFile != null ? heat : null };
            }
            finally
            {
                unsure = why;
                try { if (carvedFile != null && File.Exists(carvedFile)) File.Delete(carvedFile); } catch { }
                // the temporary copy's own objects are let go before it closes (none is used after), then it is closed
                // unsaved; the user's drawing is put in front again only when it is not (no page of it is activated)
                try { Proof3DSteps.Step("let-go", key, () => { for (int i = rel.Count - 1; i >= 0; i--) Release(rel[i]); rel.Clear(); }); } catch { }
                if (tmp != null)
                {
                    var c = tmp;
                    tmp = null;
                    Proof3DSteps.Step("close", key, () =>
                    {
                        try { c.Dirty = false; c.Close(); } catch (Exception ex) { Log.Write("3d proof: temporary copy not closed: " + ex.Message); }
                    });
                    try { Proof3DSteps.Step("let-go-copy", key, () => Release(c)); } catch { }
                }
                try { Proof3DSteps.Step("let-go-range", key, () => Release(range)); } catch { }
                try { Proof3DSteps.Step("front-again", key, () => FrontAgain(doc)); } catch { }
            }
        }

        /// <summary>Why the temporary page's coordinates may not be the face page's (its size or drawing origin differs), or null.</summary>
        private static string SameFrame(Document doc, Page page, Document tmp, Page tpage)
        {
            try
            {
                double pw = page.SizeWidth, ph = page.SizeHeight, tw = tpage.SizeWidth, th = tpage.SizeHeight;
                if (Math.Abs(pw - tw) > 0.01 || Math.Abs(ph - th) > 0.01) return "the temporary page is not the face page's size";
                if (Math.Abs(doc.DrawingOriginX - tmp.DrawingOriginX) > 0.01 || Math.Abs(doc.DrawingOriginY - tmp.DrawingOriginY) > 0.01)
                    return "the temporary page's origin is not the drawing's";
                return null;
            }
            catch (Exception ex) { return "the pages were not compared (" + ex.GetType().Name + ")"; }
        }

        /// <summary>The user's drawing put in front again, only when another document is (no page of it is activated).</summary>
        internal static void FrontAgain(Document doc)
        {
            try
            {
                var app = ToolKit.App;
                if (doc != null && app != null && !DocumentEvents.Same(app.ActiveDocument, doc)) doc.Activate();
            }
            catch { }
        }

        /// <summary>A COM object of a temporary copy let go now (never one of the user's drawing).</summary>
        internal static void Release(object o)
        {
            try { if (o != null && System.Runtime.InteropServices.Marshal.IsComObject(o)) System.Runtime.InteropServices.Marshal.ReleaseComObject(o); } catch { }
        }

        // the shapes given, saved as a transparent PNG of exactly pw x ph (anti-aliased); the export filter is let go at once
        private static void ExportPicture(Document tmp, ShapeRange shapes, string file, int pw, int ph, int ppi)
        {
            tmp.ClearSelection();
            shapes.CreateSelection();
            var f = tmp.ExportBitmap(file, cdrFilter.cdrPNG, cdrExportRange.cdrSelection, cdrImageType.cdrRGBColorImage,
                pw, ph, ppi, ppi, cdrAntiAliasingType.cdrNormalAntiAliasing, false, true, true, false,
                cdrCompressionType.cdrCompressionNone, null, null);
            try { f.Finish(); }
            finally { Release(f); }
            if (!File.Exists(file)) throw new InvalidOperationException("CorelDRAW wrote no picture");
        }
    }
}
