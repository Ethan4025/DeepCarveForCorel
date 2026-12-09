using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The Shape Builder project kept INSIDE the .cdr (owner, 2026-12-09: "can we save a shape builder config into the cdr
    /// file so when we reopen the project we can still edit the shape?"). Kept in the drawing's document properties (as
    /// DeepCarveFaceLinks and DeepCarveGranite are), so it goes with the file through Save As, copies and to another PC;
    /// the user cannot delete it by accident and writing it makes no undo step of its own.
    ///
    /// The drawing stays the record of what is drawn: every part's "DeepCarveShape" tag already holds the whole design
    /// (piece, types) and, since this change, the stone's "rev" and "at". The document blob is the index and holds what the
    /// tags lack: the list of stones (also those no longer drawn), the face pages, the quote and customer link ids, the
    /// revision and the time of each write, and the last versions that lost a conflict.
    ///
    /// Storage: the header "DeepCarveSbProject" {v, enc ("json" | "gz64"), n, len, sha256, rev, at} is written LAST, so it
    /// is the commit; the body is in "DeepCarveSbProject.0" … ".n-1", at most 30,000 characters each (GZip + base64 once
    /// the JSON is over 16 KB; nothing over 4 MB packed: then each stone keeps only its head, the tags still hold its
    /// design). "DeepCarveSbDoc" is the drawing's own id (a GUID, written with the first project).
    ///
    /// Written only inside a command that already changes the drawing (Put/Update in CorelDRAW, Remove from the list), and
    /// at Save (BeforeSave, only when something changed); never when a drawing is opened or comes to the front. A write
    /// outside a command keeps the drawing's Dirty flag as it was. No name, e-mail, phone or address is ever kept: the
    /// body goes through a whitelist (<see cref="Clean"/>).
    /// </summary>
    internal static class SbProject
    {
        public const string HeaderKey = "DeepCarveSbProject";
        public const string DocKeyTag = "DeepCarveSbDoc";
        public const int ChunkChars = 30000;
        public const int CompressOver = 16 * 1024;
        public const int MaxPacked = 4 * 1024 * 1024;
        public const int KeepConflicts = 5;
        private const int MaxChunksCleared = 400;

        // ------------------------------------------------------------------ pack and unpack (pure)

        internal sealed class Packed { public JObject Header; public List<string> Chunks; }

        /// <summary>The body text in chunks and its header (no rev/at yet). Null when it is over <see cref="MaxPacked"/>. Pure.</summary>
        internal static Packed Pack(string json) => Pack(json, true);

        /// <summary><see cref="Pack(string)"/>; compress false keeps the text as it is (the self-test's chunk edges). Pure.</summary>
        internal static Packed Pack(string json, bool compress)
        {
            if (json == null) return null;
            string enc = "json", body = json;
            if (compress && Encoding.UTF8.GetByteCount(json) > CompressOver) { body = Convert.ToBase64String(Gzip(json)); enc = "gz64"; }
            if (body.Length > MaxPacked) return null;
            var chunks = new List<string>();
            for (int at = 0; at < body.Length; at += ChunkChars) chunks.Add(body.Substring(at, Math.Min(ChunkChars, body.Length - at)));
            if (chunks.Count == 0) chunks.Add("");
            return new Packed
            {
                Header = new JObject { ["v"] = 1, ["enc"] = enc, ["n"] = chunks.Count, ["len"] = body.Length, ["sha256"] = Sha(body) },
                Chunks = chunks
            };
        }

        /// <summary>The body text from the header and its chunks, or null with the reason (missing chunk, wrong length or
        /// checksum, unknown format). Pure.</summary>
        internal static string Unpack(JObject header, Func<int, string> chunk, out string why)
        {
            why = null;
            try
            {
                if (header == null) { why = "no header"; return null; }
                if ((int?)header["v"] != 1) { why = "unknown version " + header["v"]; return null; }
                int n = (int?)header["n"] ?? -1, len = (int?)header["len"] ?? -1;
                var enc = (string)header["enc"];
                if (n < 1 || n > MaxPacked / ChunkChars + 2 || len < 0) { why = "bad header"; return null; }
                var sb = new StringBuilder(Math.Max(0, len));
                for (int i = 0; i < n; i++)
                {
                    var c = chunk(i);
                    if (c == null) { why = "chunk " + i + " missing"; return null; }
                    sb.Append(c);
                }
                var body = sb.ToString();
                if (body.Length != len) { why = "length " + body.Length + " not " + len; return null; }
                if (!string.Equals(Sha(body), (string)header["sha256"], StringComparison.OrdinalIgnoreCase)) { why = "checksum does not match"; return null; }
                if (enc == "json") return body;
                if (enc == "gz64") return Gunzip(Convert.FromBase64String(body));
                why = "unknown format " + enc;
                return null;
            }
            catch (Exception ex) { why = ex.GetType().Name; return null; }
        }

        /// <summary>JSON read with its text kept as text (a time stays the string it was written as, never a DateTime). Pure.</summary>
        internal static JObject Json(string text)
        {
            using (var r = new JsonTextReader(new StringReader(text ?? "")) { DateParseHandling = DateParseHandling.None })
            {
                var o = JObject.Load(r);
                while (r.Read()) { if (r.TokenType != JsonToken.Comment) throw new JsonReaderException("more after the object"); }
                return o;
            }
        }

        internal static string Sha(string s)
        {
            using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""))).Replace("-", "").ToLowerInvariant();
        }

        private static byte[] Gzip(string s)
        {
            var raw = Encoding.UTF8.GetBytes(s);
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, CompressionLevel.Optimal, true)) gz.Write(raw, 0, raw.Length);
                return ms.ToArray();
            }
        }

        private static string Gunzip(byte[] b)
        {
            using (var ms = new MemoryStream(b))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var r = new StreamReader(gz, Encoding.UTF8))
                return r.ReadToEnd();
        }

        /// <summary>
        /// The key of chunk i of a chunk set. Two sets are used in turn ("DeepCarveSbProject.0…" and ".b0…"): a write fills
        /// the set the header does NOT name, then the header (the commit) names it, then the old set is cleared. A write that
        /// stops half way leaves the old header and its whole set as they were, so the last good project is still read. Pure.
        /// </summary>
        internal static string ChunkKey(int set, int i) => set == 1 ? HeaderKey + ".b" + i : HeaderKey + "." + i;

        internal static int SetOf(JObject header) => (int?)header?["set"] == 1 ? 1 : 0;

        // ------------------------------------------------------------------ the body (pure)

        /// <summary>
        /// The project with only the fields of its schema (anything else is dropped, so no name, e-mail, phone or address of
        /// a customer can be kept by mistake). The design (piece, types) is copied as it is: the drawing's own part tags
        /// hold exactly the same. Pure.
        /// </summary>
        internal static JObject Clean(JObject p)
        {
            var o = new JObject { ["v"] = 1 };
            if (p == null) { o["stones"] = new JArray(); return o; }
            CopyInt(p, o, "rev"); CopyStr(p, o, "at"); CopyStr(p, o, "app"); CopyStr(p, o, "order"); CopyStr(p, o, "doc"); CopyStr(p, o, "shop");
            var stones = new JArray();
            foreach (var s in (p["stones"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var c = CleanStone(s);
                if (c != null) stones.Add(c);
            }
            o["stones"] = stones;
            var conflicts = new JArray();
            foreach (var c in (p["conflicts"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var k = new JObject();
                CopyStr(c, k, "stone"); CopyInt(c, k, "rev"); CopyStr(c, k, "at"); CopyStr(c, k, "what"); CopyStr(c, k, "keptAt"); CopyStr(c, k, "name");
                if (c["piece"] != null && c["piece"].Type != JTokenType.Null) k["piece"] = c["piece"].DeepClone();
                if (c["types"] is JArray ct) k["types"] = ct.DeepClone();
                if (c["quote"] is JObject cq) k["quote"] = CleanQuote(cq);
                if (k["stone"] != null) conflicts.Add(k);
            }
            while (conflicts.Count > KeepConflicts) conflicts.RemoveAt(0);
            if (conflicts.Count > 0) o["conflicts"] = conflicts;
            return o;
        }

        private static JObject CleanStone(JObject s)
        {
            var id = Str(s, "stone");
            if (id == null) return null;
            var o = new JObject { ["stone"] = id };
            CopyInt(s, o, "rev"); CopyStr(s, o, "at"); CopyStr(s, o, "name"); CopyStr(s, o, "itemType");
            if ((bool?)s["notDrawn"] == true) o["notDrawn"] = true;
            if (s["piece"] != null && s["piece"].Type != JTokenType.Null) o["piece"] = s["piece"].DeepClone();
            if (s["types"] is JArray t) o["types"] = t.DeepClone();
            if (s["parts"] is JArray parts)
            {
                var a = new JArray();
                foreach (var x in parts.OfType<JObject>())
                {
                    var k = new JObject();
                    CopyStr(x, k, "partId"); CopyStr(x, k, "name"); CopyStr(x, k, "role"); CopyStr(x, k, "pieceId"); CopyStr(x, k, "page");
                    if (k.Count > 0) a.Add(k);
                }
                o["parts"] = a;
            }
            if (s["faces"] is JArray faces)
            {
                var a = new JArray();
                foreach (var x in faces.OfType<JObject>())
                {
                    var k = new JObject();
                    CopyStr(x, k, "key"); CopyStr(x, k, "pageName"); CopyStr(x, k, "piece");
                    if (k["key"] != null) a.Add(k);
                }
                o["faces"] = a;
            }
            if (s["quote"] is JObject q) o["quote"] = CleanQuote(q);
            CopyStr(s, o, "orderLinkId");
            if (s["customerLinkId"] is JObject cu)
            {
                var k = new JObject();
                CopyStr(cu, k, "org"); CopyStr(cu, k, "contact"); CopyStr(cu, k, "at");
                if (k.Count > 0) o["customerLinkId"] = k;
            }
            return o;
        }

        // a quote link as this PC keeps it (SbQuote.Keep): its number, version, the signatures it sent (group, finish, sides,
        // quantity: no customer data), the part ids of its lines and when it was kept
        private static JObject CleanQuote(JObject q)
        {
            var k = new JObject();
            CopyStr(q, k, "quote"); CopyInt(q, k, "version"); CopyStr(q, k, "at");
            foreach (var n in new[] { "sent", "svc", "ids" }) if (q[n] is JArray a) k[n] = a.DeepClone();
            return k;
        }

        private static void CopyStr(JObject from, JObject to, string name) { var v = Str(from, name); if (v != null) to[name] = v; }
        private static void CopyInt(JObject from, JObject to, string name)
        {
            var t = from?[name];
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return;
            to[name] = (long)(double)t;
        }
        internal static string Str(JObject o, string name)
        {
            var t = o?[name];
            if (t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Object || t.Type == JTokenType.Array) return null;
            // a time read with date parsing (tools.json, ToolSettings) stays a full UTC time: "o" keeps its fractions and its
            // "Z" (the invariant text "12/09/2026 09:31:00" dropped both, and two quote edits in one second then tied)
            if (t.Type == JTokenType.Date) return IsoOf(((JValue)t).Value);
            var s = ((string)t)?.Trim();
            return string.IsNullOrEmpty(s) ? null : s;
        }

        internal static string IsoOf(object v)
        {
            if (v is DateTimeOffset o) return o.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
            if (v is DateTime t) return (t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : t.ToUniversalTime()).ToString("o", CultureInfo.InvariantCulture);
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        internal static DateTime When(string iso)
            => DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : DateTime.MinValue;

        internal static string Now() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ the stones the drawing holds (pure)

        /// <summary>One stone as its part tags on the drawing tell it.</summary>
        internal sealed class TagStone
        {
            public string Stone, Name, ItemType, At, Page;
            public JToken Piece, Types;
            public long Rev;
            public List<JObject> Parts = new List<JObject>();
            public List<JObject> Faces = new List<JObject>();
        }

        /// <summary>
        /// The Shape Builder stones in these part tags ("DeepCarveShape" with builder "sb"; end views, previews and the old
        /// Shapes tab's stones left out), grouped by stone id: the design from the primary part (else the design most of the
        /// parts carry), its rev/at the newest any part has. page: the page name each tag was found on. Pure.
        /// </summary>
        internal static List<TagStone> GroupTags(IEnumerable<(string Page, string Tag)> tags)
        {
            var by = new Dictionary<string, List<(string Page, JObject T)>>(StringComparer.Ordinal);
            var order = new List<string>();
            foreach (var (page, text) in tags)
            {
                JObject t;
                try { t = Json(text ?? ""); } catch { continue; }
                if ((string)t["builder"] != SbDraw.Builder || ((bool?)t["preview"] ?? false)) continue;
                var id = Str(t, "stone");
                if (id == null) continue;
                if (!by.TryGetValue(id, out var l)) { by[id] = l = new List<(string, JObject)>(); order.Add(id); }
                l.Add((page, t));
            }
            var list = new List<TagStone>();
            foreach (var id in order)
            {
                var all = by[id];
                var body = all.Where(x => (string)x.T["part"] != SbDraw.EndViewRole && (string)x.T["view"] != "end").ToList();
                if (body.Count == 0) body = all;
                var withPiece = body.Where(x => x.T["piece"] is JObject).ToList();
                (string Page, JObject T) main = withPiece.FirstOrDefault(x => (bool?)x.T["primary"] == true);
                if (main.T == null && withPiece.Count > 0)
                    main = withPiece.GroupBy(x => x.T["piece"].ToString(Formatting.None)).OrderByDescending(g => g.Count()).First().First();
                if (main.T == null) main = body[0];
                var ts = new TagStone
                {
                    Stone = id, Piece = main.T["piece"], Types = main.T["types"], Page = main.Page,
                    ItemType = Str(main.T, "itemType") ?? Str(main.T["piece"] as JObject, "itemType"),
                    Rev = all.Max(x => (long?)x.T["rev"] ?? 0),
                    At = all.Select(x => Str(x.T, "at")).Where(a => a != null).OrderByDescending(When).FirstOrDefault()
                };
                var name = Str(main.T["piece"] as JObject, "projectName") ?? Str(main.T["piece"] as JObject, "name");
                ts.Name = name ?? Str(main.T, "name");
                foreach (var x in body)
                {
                    var k = new JObject();
                    CopyStr(x.T, k, "partId"); CopyStr(x.T, k, "name"); CopyStr(x.T, k, "pieceId");
                    var role = Str(x.T, "part"); if (role != null) k["role"] = role;
                    if (x.Page != null) k["page"] = x.Page;
                    ts.Parts.Add(k);
                }
                list.Add(ts);
            }
            return list;
        }

        // ------------------------------------------------------------------ which side wins (pure)

        internal sealed class Merged
        {
            public JObject Project;
            /// <summary>Plain words for the page (Undo, not drawn).</summary>
            public List<string> Notes = new List<string>();
            /// <summary>One line per decision, both revs and times, for the log.</summary>
            public List<string> Log = new List<string>();
            /// <summary>Quote links to put in tools.json (the file has one this PC does not, or the file's won).</summary>
            public List<(string Key, JObject Quote)> LocalPut = new List<(string, JObject)>();
            /// <summary>tools.json links that lost to the file's, kept under key + ".older".</summary>
            public List<(string Key, JObject Quote)> LocalOlder = new List<(string, JObject)>();
            /// <summary>Something here differs from the file's body (the next write takes it).</summary>
            public bool Changed;
        }

        /// <summary>
        /// The project from the file's body, the stones drawn (their tags) and this PC's quote links (tools.json
        /// shapebuilder.quotes, by SbQuote.StoneKeyOf). Design: the drawing wins whenever its rev or design differs from the
        /// file's (an Undo takes the shapes back; what is on the artboard is the truth); the file's version is kept in
        /// conflicts. A stone in the file that is not drawn stays in the list as notDrawn (its design is never dropped). A
        /// drawn stone the file does not know is added. Quote links: the newer "at" wins; a tie goes to the file; the loser
        /// is kept (conflicts for the file's, ".older" for tools.json's); a link only in the file goes to tools.json (a new
        /// PC), so Request Quote revises it instead of making a second quote. Pure.
        /// </summary>
        internal static Merged Merge(JObject file, IList<TagStone> drawn, Func<string, JObject> localQuote)
        {
            var m = new Merged();
            var p = Clean(file);
            var stones = (JArray)p["stones"];
            var conflicts = p["conflicts"] as JArray ?? new JArray();
            var drawnBy = new Dictionary<string, TagStone>(StringComparer.Ordinal);
            foreach (var d in drawn ?? new List<TagStone>()) if (d?.Stone != null && !drawnBy.ContainsKey(d.Stone)) drawnBy[d.Stone] = d;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var keep = new JArray();
            foreach (JObject s in stones)
            {
                var id = (string)s["stone"];
                if (!seen.Add(id)) { m.Changed = true; continue; }
                long fileRev = (long?)s["rev"] ?? 0;
                var fileAt = Str(s, "at");
                var label = Str(s, "name") ?? id;
                if (drawnBy.TryGetValue(id, out var d))
                {
                    if ((bool?)s["notDrawn"] == true) { s.Remove("notDrawn"); m.Changed = true; }
                    bool samePiece = JToken.DeepEquals(s["piece"], d.Piece) && JToken.DeepEquals(s["types"], d.Types);
                    if (!samePiece && d.Piece != null && d.Piece.Type != JTokenType.Null && (d.Rev > fileRev || s["piece"] == null || s["piece"].Type == JTokenType.Null))
                    {
                        // the normal case: the stone was updated after the file's list was written (Put/Update, before Noted), or the
                        // file kept only the stone's head (a project over the size cap)
                        s["piece"] = d.Piece.DeepClone();
                        if (d.Types != null && d.Types.Type != JTokenType.Null) s["types"] = d.Types.DeepClone(); else s.Remove("types");
                        s["rev"] = d.Rev; if (d.At != null) s["at"] = d.At;
                        m.Changed = true;
                    }
                    else if (!samePiece && d.Piece != null && d.Piece.Type != JTokenType.Null)
                    {
                        // the drawing is older than (or as old as) the file's list and differs: Undo took the shapes back.
                        // What is on the artboard wins; the file's version is kept in conflicts.
                        conflicts.Add(new JObject { ["stone"] = id, ["rev"] = fileRev, ["at"] = fileAt, ["what"] = "design", ["piece"] = s["piece"]?.DeepClone(), ["types"] = s["types"]?.DeepClone(), ["keptAt"] = Now() });
                        if (d.Rev < fileRev) m.Notes.Add("The stone on the artboard is older than its saved details (probably Undo). Using what is drawn.");
                        m.Log.Add("project " + label + ": kept the drawing's design rev " + d.Rev + " (" + (d.At ?? "no time") + ") over the file's rev " + fileRev + " (" + (fileAt ?? "no time") + ")");
                        s["piece"] = d.Piece.DeepClone();
                        if (d.Types != null && d.Types.Type != JTokenType.Null) s["types"] = d.Types.DeepClone(); else s.Remove("types");
                        s["rev"] = d.Rev; if (d.At != null) s["at"] = d.At;
                        m.Changed = true;
                    }
                    if (d.Name != null && Str(s, "name") != d.Name) { s["name"] = d.Name; m.Changed = true; }
                    if (d.ItemType != null && Str(s, "itemType") != d.ItemType) { s["itemType"] = d.ItemType; m.Changed = true; }
                    var parts = new JArray(d.Parts.Select(x => (JToken)x.DeepClone()));
                    if (!JToken.DeepEquals(s["parts"], parts)) { s["parts"] = parts; m.Changed = true; }
                    if (d.Faces.Count > 0 || s["faces"] != null)
                    {
                        var faces = new JArray(d.Faces.Select(x => (JToken)x.DeepClone()));
                        if (!JToken.DeepEquals(s["faces"] ?? new JArray(), faces)) { s["faces"] = faces; m.Changed = true; }
                    }
                }
                else if ((bool?)s["notDrawn"] != true)
                {
                    s["notDrawn"] = true; m.Changed = true;
                    m.Log.Add("project " + label + ": in the file (rev " + fileRev + ") but not drawn; kept in the list");
                }
                if ((bool?)s["notDrawn"] == true) m.Notes.Add(label + " is no longer drawn. Redraw it or remove it from the list.");
                MergeQuote(m, s, label, localQuote, conflicts);
                keep.Add(s);
            }
            foreach (var d in drawn ?? new List<TagStone>())
            {
                if (d?.Stone == null || !seen.Add(d.Stone)) continue;
                var s = new JObject { ["stone"] = d.Stone, ["rev"] = d.Rev };
                if (d.At != null) s["at"] = d.At;
                if (d.Name != null) s["name"] = d.Name;
                if (d.ItemType != null) s["itemType"] = d.ItemType;
                if (d.Piece != null && d.Piece.Type != JTokenType.Null) s["piece"] = d.Piece.DeepClone();
                if (d.Types != null && d.Types.Type != JTokenType.Null) s["types"] = d.Types.DeepClone();
                s["parts"] = new JArray(d.Parts.Select(x => (JToken)x.DeepClone()));
                if (d.Faces.Count > 0) s["faces"] = new JArray(d.Faces.Select(x => (JToken)x.DeepClone()));
                if (file != null) m.Log.Add("project " + (d.Name ?? d.Stone) + ": drawn but not in the file; added (rev " + d.Rev + ")");
                MergeQuote(m, s, d.Name ?? d.Stone, localQuote, conflicts);
                keep.Add(s);
                m.Changed = true;
            }
            p["stones"] = keep;
            while (conflicts.Count > KeepConflicts) conflicts.RemoveAt(0);
            if (conflicts.Count > 0) p["conflicts"] = conflicts; else p.Remove("conflicts");
            m.Project = Clean(p);
            return m;
        }

        private static void MergeQuote(Merged m, JObject s, string label, Func<string, JObject> localQuote, JArray conflicts)
        {
            var id = (string)s["stone"];
            var key = SbQuote.StoneKeyOf(id);
            var fq = s["quote"] as JObject;
            if (fq != null && Str(fq, "quote") == null) { s.Remove("quote"); fq = null; m.Changed = true; }
            JObject lq = null;
            try { lq = key == null ? null : localQuote?.Invoke(key); } catch { lq = null; }
            if (lq != null) { lq = CleanQuote(lq); if (Str(lq, "quote") == null) lq = null; }
            if (fq == null && lq == null) return;
            if (lq == null)
            {
                m.LocalPut.Add((key, (JObject)fq.DeepClone()));
                m.Log.Add("project " + label + ": quote " + Str(fq, "quote") + " v" + fq["version"] + " is in the file only; this PC now remembers it");
                return;
            }
            if (fq == null)
            {
                s["quote"] = lq; m.Changed = true;
                return;
            }
            if (Str(fq, "quote") == Str(lq, "quote") && (long?)fq["version"] == (long?)lq["version"]
                && JToken.DeepEquals(fq["ids"], lq["ids"]) && JToken.DeepEquals(fq["sent"], lq["sent"]) && JToken.DeepEquals(fq["svc"], lq["svc"])) return;
            var fAt = When(Str(fq, "at")); var lAt = When(Str(lq, "at"));
            if (lAt > fAt)
            {
                conflicts.Add(new JObject { ["stone"] = id, ["at"] = Str(fq, "at"), ["what"] = "quote", ["quote"] = fq.DeepClone(), ["keptAt"] = Now() });
                s["quote"] = lq; m.Changed = true;
                m.Log.Add("project " + label + ": kept this PC's quote " + Str(lq, "quote") + " v" + lq["version"] + " (" + Str(lq, "at") + ") over the file's " + Str(fq, "quote") + " v" + fq["version"] + " (" + (Str(fq, "at") ?? "no time") + ")");
            }
            else
            {
                m.LocalOlder.Add((key + ".older", lq));
                m.LocalPut.Add((key, (JObject)fq.DeepClone()));
                m.Log.Add("project " + label + ": kept the file's quote " + Str(fq, "quote") + " v" + fq["version"] + " (" + (Str(fq, "at") ?? "no time") + ") over this PC's " + Str(lq, "quote") + " v" + lq["version"] + " (" + (Str(lq, "at") ?? "no time") + ")");
            }
        }

        /// <summary>The project's text without its own rev and time (two writes of the same stones compare equal). Pure.</summary>
        internal static string Content(JObject p)
        {
            var c = Clean(p);
            c.Remove("rev"); c.Remove("at"); c.Remove("app");
            return c.ToString(Formatting.None);
        }

        /// <summary>The project cut to its stones' heads (no design, no conflicts), for a body over the size cap: the part
        /// tags still hold each design (a stone no longer drawn keeps its own). Pure.</summary>
        internal static JObject Heads(JObject p)
        {
            var c = Clean(p);
            c.Remove("conflicts");
            // a stone no longer drawn keeps its design: no part tag holds it any more
            foreach (var s in ((JArray)c["stones"]).OfType<JObject>()) { if ((bool?)s["notDrawn"] == true) continue; s.Remove("piece"); s.Remove("types"); s["headOnly"] = true; }
            return c;
        }

        /// <summary>
        /// What the page is told about a drawing ("project" event): its id, where the stones were read from, plain notes, and
        /// each stone (newest first) with its design so it opens like a selected stone. Pure.
        /// </summary>
        internal static JObject ForPage(string docKey, string docName, string source, bool legacy, string note, JObject project)
        {
            var stones = new JArray();
            foreach (var s in ((project?["stones"] as JArray) ?? new JArray()).OfType<JObject>().OrderByDescending(x => When(Str(x, "at"))).ThenByDescending(x => (long?)x["rev"] ?? 0))
            {
                var id = Str(s, "stone");
                if (id == null) continue;
                stones.Add(new JObject
                {
                    ["stone"] = id, ["name"] = Str(s, "name") ?? "Stone", ["rev"] = (long?)s["rev"] ?? 0, ["at"] = Str(s, "at"),
                    ["notDrawn"] = (bool?)s["notDrawn"] == true, ["piece"] = s["piece"]?.DeepClone(), ["types"] = s["types"]?.DeepClone() ?? new JArray(),
                    ["legacy"] = null, ["faces"] = (s["faces"] as JArray)?.Count ?? 0, ["quote"] = Str(s["quote"] as JObject, "quote")
                });
            }
            return new JObject
            {
                ["docKey"] = docKey, ["docName"] = docName, ["source"] = source, ["legacy"] = legacy, ["note"] = note,
                ["stones"] = stones, ["rev"] = (long?)project?["rev"] ?? 0
            };
        }

        // ------------------------------------------------------------------ the drawing (CorelDRAW)

        internal sealed class FileRead { public JObject Project; public string Status = "none"; public string Why; public long Rev; }

        /// <summary>The project the file holds: Status "none" (no header), "ok", or "bad" (the header is there but the body
        /// could not be read: Why). Reads only.</summary>
        internal static FileRead ReadFile(Document d)
        {
            var r = new FileRead();
            if (d == null) return r;
            var head = ToolKit.GetDocTag(d, HeaderKey);
            if (string.IsNullOrEmpty(head)) return r;
            JObject h;
            try { h = Json(head); }
            catch { r.Status = "bad"; r.Why = "header not readable"; return r; }
            r.Rev = (long?)h["rev"] ?? 0;
            int set = SetOf(h);
            var json = Unpack(h, i => ToolKit.GetDocTag(d, ChunkKey(set, i)), out var why);
            if (json == null) { r.Status = "bad"; r.Why = why; return r; }
            try { r.Project = Json(json); r.Status = "ok"; }
            catch { r.Status = "bad"; r.Why = "body not readable"; }
            return r;
        }

        /// <summary>Every Shape Builder stone drawn in the drawing (all pages, read only), with its face pages.</summary>
        internal static List<TagStone> ScanTags(Document d)
        {
            var tags = new List<(string, string)>();
            var faces = new Dictionary<string, List<JObject>>(StringComparer.Ordinal);
            foreach (Page page in d.Pages)
            {
                string pageName = null;
                try { pageName = page.Name; } catch { }
                try
                {
                    var mark = SbLinks.Mark(page);
                    var st = Str(mark, "stone");
                    if (st != null && Str(mark, "key") != null)
                    {
                        if (!faces.TryGetValue(st, out var l)) faces[st] = l = new List<JObject>();
                        var f = new JObject { ["key"] = Str(mark, "key"), ["pageName"] = pageName ?? Str(mark, "name") };
                        var pc = Str(mark, "piece"); if (pc != null) f["piece"] = pc;
                        l.Add(f);
                    }
                }
                catch { }
                List<(Shape Shape, ShapesBuilder.PartTag Tag)> parts;
                try { parts = ShapesBuilder.Stones(page); } catch { continue; }
                foreach (var (shape, _) in parts)
                {
                    var t = ToolKit.GetTag(shape, SbDraw.Tag);
                    if (!string.IsNullOrEmpty(t)) tags.Add((pageName, t));
                }
            }
            var list = GroupTags(tags);
            foreach (var s in list) if (faces.TryGetValue(s.Stone, out var f)) s.Faces = f;
            return list;
        }

        /// <summary>This PC's quote link of a stone (tools.json), or null.</summary>
        private static JObject LocalQuote(string key)
        {
            try { return ToolSettings.Get<JObject>(QuotesKey)?[key] as JObject; } catch { return null; }
        }
        private const string QuotesKey = "shapebuilder.quotes";

        private static void PutLocal(Merged m)
        {
            if (m.LocalPut.Count == 0 && m.LocalOlder.Count == 0) return;
            try
            {
                var all = ToolSettings.Get<JObject>(QuotesKey) ?? new JObject();
                foreach (var (k, q) in m.LocalOlder) all[k] = q;
                foreach (var (k, q) in m.LocalPut) all[k] = q;
                ToolSettings.Put(QuotesKey, all);
            }
            catch (Exception ex) { Log.Write("shape builder: project quote links not kept on this PC: " + ex.GetType().Name); }
        }

        /// <summary>The customer link ids this PC picked for the stone (ids only), or null.</summary>
        private static JObject LocalCustomer(string stone)
        {
            try
            {
                var all = ToolSettings.Get<JObject>(SbCustomers.PicksKey);
                if (all?[SbQuote.StoneKeyOf(stone)] is JObject o) return new JObject { ["org"] = Str(o, "org"), ["contact"] = Str(o, "contact"), ["at"] = Str(o, "at") };
            }
            catch { }
            return null;
        }

        /// <summary>The drawing's project as it is now: the file's body merged with the stones drawn and this PC's links. Reads
        /// the drawing only. putLocal (Put/Update and Save only, never on open): tools.json takes the quote links the file has
        /// (see <see cref="Merge"/>), and only when the drawing was last written by this shop.</summary>
        internal static (FileRead File, Merged Merged) Current(Document d, bool putLocal)
        {
            var f = ReadFile(d);
            List<TagStone> drawn;
            try { drawn = ScanTags(d); }
            catch (Exception ex) { Log.Write("shape builder: project: the stones were not read from the drawing: " + ex.Message); drawn = new List<TagStone>(); }
            var m = Merge(f.Project, drawn, LocalQuote);
            foreach (var s in ((JArray)m.Project["stones"]).OfType<JObject>())
            {
                if (s["customerLinkId"] == null && LocalCustomer((string)s["stone"]) is JObject cu && Str(cu, "org") != null) { s["customerLinkId"] = cu; m.Changed = true; }
            }
            m.Project = Clean(m.Project);
            if (putLocal && (m.LocalPut.Count > 0 || m.LocalOlder.Count > 0))
            {
                if (SameShop(f.Project, ShopMark())) PutLocal(m);
                else LogOnce("project: the quote links in this drawing were not copied to this PC (the drawing was last written by another shop, or no one is signed in)");
            }
            foreach (var l in m.Log) LogOnce(l);
            return (f, m);
        }

        private static readonly HashSet<string> _logged = new HashSet<string>(StringComparer.Ordinal);
        // a decision is logged once (the same drawing is read again each time it comes to the front)
        private static void LogOnce(string line)
        {
            lock (_logged)
            {
                if (_logged.Count > 500) _logged.Clear();
                if (!_logged.Add(line)) return;
            }
            Log.Write("shape builder: " + line);
        }

        /// <summary>The next project revision: one more than the file's header (the tags never run ahead of it).</summary>
        internal static long NextRev(Document d)
        {
            long rev = 0;
            try { var h = ToolKit.GetDocTag(d, HeaderKey); if (!string.IsNullOrEmpty(h)) rev = (long?)Json(h)["rev"] ?? 0; } catch { }
            return rev + 1;
        }

        /// <summary>The drawing's own id for the page (DeepCarveSbDoc, else its file, else its title). Reads only.</summary>
        internal static string DocKeyOf(Document d)
        {
            if (d == null) return null;
            var g = ToolKit.GetDocTag(d, DocKeyTag);
            if (!string.IsNullOrEmpty(g))
            {
                // a Save As copy open beside its original carries the same id: its file (else its title) tells them apart
                if (OtherOpenWith(d, g))
                {
                    string f = null;
                    try { f = d.FullFileName; } catch { }
                    if (string.IsNullOrEmpty(f)) { try { f = d.Title; } catch { } }
                    return g + "|" + (f ?? "").ToLowerInvariant();
                }
                return g;
            }
            try { var f = d.FullFileName; if (!string.IsNullOrEmpty(f)) return "file:" + f.ToLowerInvariant(); } catch { }
            try { return "doc:" + d.Title; } catch { return null; }
        }

        /// <summary>
        /// Writes the project into the drawing: the chunks first, the header last (the commit), chunks left over from a longer
        /// project cleared. Call inside the command that changes the drawing, or with keepDirty (a write outside a command
        /// leaves the drawing's Dirty flag as it was). False when nothing could be written (logged).
        /// </summary>
        internal static bool Write(Document d, JObject project, long rev, bool keepDirty)
        {
            if (d == null || project == null) return false;
            bool dirty = true;
            if (keepDirty) { try { dirty = d.Dirty; } catch { } }
            try
            {
                var p = Clean(project);
                p["rev"] = rev; p["at"] = Now();
                try { p["app"] = typeof(SbProject).Assembly.GetName().Version?.ToString(); } catch { }
                var docKey = ToolKit.GetDocTag(d, DocKeyTag);
                // a Save As copy carries its original's id: when both are open, the one written to gets an id of its own, so
                // the two are two projects from then on (each file holds its own stones anyway)
                if (!string.IsNullOrEmpty(docKey) && OtherOpenWith(d, docKey))
                {
                    Log.Write("shape builder: project: this drawing had the same id as another open drawing (a Save As copy); it gets its own");
                    docKey = null;
                }
                if (string.IsNullOrEmpty(docKey)) { docKey = Guid.NewGuid().ToString("N"); ToolKit.SetDocTag(d, DocKeyTag, docKey); }
                p["doc"] = docKey;
                var shop = ShopMark();
                if (shop != null) p["shop"] = shop;
                // the order number of an order's drawing (the link id only; the drawing's own file name says it already)
                try
                {
                    var order = SbFaces.OrderOf(d).Order;
                    if (!string.IsNullOrWhiteSpace(order))
                    {
                        p["order"] = order.Trim();
                        foreach (var s in ((JArray)p["stones"]).OfType<JObject>()) s["orderLinkId"] = order.Trim();
                    }
                }
                catch { }
                var json = p.ToString(Formatting.None);
                var packed = Pack(json);
                if (packed == null)
                {
                    Log.Write("shape builder: project too large for the drawing (" + json.Length + " characters); only each stone's head is kept, the designs stay on the stones");
                    var heads = Heads(p); heads["rev"] = rev; heads["at"] = p["at"]; heads["app"] = p["app"]; heads["doc"] = docKey;
                    if (p["shop"] != null) heads["shop"] = p["shop"];
                    packed = Pack(heads.ToString(Formatting.None));
                    if (packed == null) { Log.Write("shape builder: project not written (too large even without the designs)"); return false; }
                }
                // the chunks go into the set the header does not name; the header (the commit) then names it; the old set is
                // cleared last. A write that stops half way leaves the last good project readable.
                int oldN = 0, oldSet = 0; bool hadHeader = false;
                try { var h = ToolKit.GetDocTag(d, HeaderKey); if (!string.IsNullOrEmpty(h)) { var hj = Json(h); oldN = (int?)hj["n"] ?? 0; oldSet = SetOf(hj); hadHeader = true; } } catch { }
                int set = hadHeader ? 1 - oldSet : 0;
                for (int i = 0; i < packed.Chunks.Count; i++) ToolKit.SetDocTag(d, ChunkKey(set, i), packed.Chunks[i]);
                // a chunk of this set past the new end (from a write two times back, or one that stopped half way)
                ClearChunks(d, set, packed.Chunks.Count, 0);
                var head = packed.Header; head["rev"] = rev; head["at"] = p["at"]; head["set"] = set;
                ToolKit.SetDocTag(d, HeaderKey, head.ToString(Formatting.None));
                if (hadHeader && oldSet != set) ClearChunks(d, oldSet, 0, oldN);
                // crash review 2026-12-09 (owner's log "1 stones, 1 part" after a base was added): "part" was the number of
                // stored chunks, not of the stone's parts; the line now names both, so a base that was drawn shows as a part
                var stonesArr = (JArray)p["stones"];
                int drawnParts = stonesArr.OfType<JObject>().Sum(s => (s["parts"] as JArray)?.Count ?? 0);
                Log.Write("shape builder: project rev " + rev + " kept in the drawing (" + stonesArr.Count + " stone" + (stonesArr.Count == 1 ? "" : "s")
                    + ", " + drawnParts + " drawn part" + (drawnParts == 1 ? "" : "s") + ", stored in " + packed.Chunks.Count + " chunk" + (packed.Chunks.Count == 1 ? "" : "s") + ", " + head["enc"] + ")");
                return true;
            }
            catch (Exception ex) { Log.Write("shape builder: project not kept in the drawing: " + ex.Message); return false; }
            finally { if (keepDirty && !dirty) { try { d.Dirty = false; } catch { } } }
        }

        // clears the chunks of a set from "from" on: at least up to "atLeast", then until the first one that is not there
        private static void ClearChunks(Document d, int set, int from, int atLeast)
        {
            for (int i = from; i < MaxChunksCleared; i++)
            {
                if (i >= atLeast && ToolKit.GetDocTag(d, ChunkKey(set, i)) == null) break;
                ToolKit.SetDocTag(d, ChunkKey(set, i), null);
            }
        }

        /// <summary>
        /// The signed-in shop, as a mark only (the first 16 characters of a SHA-256 of its organization id: never the id, a
        /// name or an e-mail), or null when signed out. A quote link in a drawing is copied to this PC only when the drawing
        /// was last written by the same shop (a .cdr from another shop never puts its quote numbers here).
        /// </summary>
        internal static string ShopMark()
        {
            try
            {
                var org = AddonRuntime.Session?.Account?.OrgId;
                return string.IsNullOrWhiteSpace(org) ? null : Sha("deepcarve-shop:" + org.Trim()).Substring(0, 16);
            }
            catch { return null; }
        }

        /// <summary>Whether the file's quote links may be copied to this PC: the drawing was last written by this shop. Pure.</summary>
        internal static bool SameShop(JObject fileProject, string shop) => shop != null && Str(fileProject, "shop") == shop;

        // another open drawing carries this id (a Save As copy open beside its original). Reads only.
        private static bool OtherOpenWith(Document d, string docKey)
        {
            try
            {
                foreach (Document o in ToolKit.App.Documents)
                {
                    if (DocumentEvents.Same(o, d)) continue;
                    if (ToolKit.GetDocTag(o, DocKeyTag) == docKey) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// Put/Update in CorelDRAW (inside SbDraw.Build's command, after the new parts are drawn with this rev): the drawing's
        /// project is read again from the file, the tags and this PC's links, and written with this rev. Never throws.
        /// </summary>
        internal static void Noted(Document d, string stone, long rev)
        {
            try
            {
                var (_, m) = Current(d, true);
                Write(d, m.Project, rev, false);
            }
            catch (Exception ex) { Log.Write("shape builder: project not kept after the update of " + stone + ": " + ex.Message); }
        }

        /// <summary>At Save: the project is written again when anything in it changed (a quote, the face pages, a stone moved
        /// or deleted). Nothing is written for a drawing with no Shape Builder stone and no project. Never throws.</summary>
        internal static void BeforeSave(Document d)
        {
            if (d == null || Proof3D.Proof3DArt.Exporting) return;
            try
            {
                var (f, m) = Current(d, true);
                bool any = ((JArray)m.Project["stones"]).Count > 0;
                if (f.Status == "none" && !any) return;
                if (f.Status == "ok" && (Content(f.Project) == Content(m.Project) || Content(f.Project) == Content(Heads(m.Project)))) return;
                Write(d, m.Project, NextRev(d), true);
            }
            catch (Exception ex) { Log.Write("shape builder: project not refreshed at save: " + ex.Message); }
        }

        /// <summary>
        /// The "project" event for the page about this drawing (read only: nothing is written to the drawing). Never throws:
        /// a drawing that cannot be read gives source "none".
        /// </summary>
        internal static JObject PageEvent(Document d)
        {
            string key = null, name = null;
            try
            {
                if (d == null) return ForPage(null, null, "none", false, null, null);
                key = DocKeyOf(d);
                try { name = d.Title; } catch { }
                // read only: neither the drawing nor tools.json is written when a drawing is opened or comes to the front
                var (f, m) = Current(d, false);
                bool any = ((JArray)m.Project["stones"]).Count > 0;
                string source = f.Status == "ok" ? "file" : any ? "drawing" : "none";
                bool legacy = f.Status == "none" && any;
                string note = null;
                if (f.Status == "bad")
                {
                    note = any ? "This drawing's saved stone details could not be read. The stones were read from the drawing itself." : null;
                    Log.Write("shape builder: project in the drawing not readable (" + f.Why + "); " + (any ? "the stones were read from the drawing" : "no stone in the drawing"));
                }
                var undo = m.Notes.FirstOrDefault(n => n.StartsWith("The stone on the artboard", StringComparison.Ordinal));
                if (undo != null) note = note == null ? undo : note + " " + undo;
                return ForPage(key, name, source, legacy, note, m.Project);
            }
            catch (Exception ex)
            {
                Log.Write("shape builder: project not read: " + ex.Message);
                return ForPage(key, name, "none", false, null, null);
            }
        }

        /// <summary>
        /// project.forget { stone }: a stone that is no longer drawn is taken off the drawing's list. Its design is kept in
        /// the project's conflicts (the last 5), so it is not lost at once. Whether CorelDRAW's Undo takes back a document
        /// property is not known, so no Undo is promised. A stone still drawn is refused (delete it in CorelDRAW first).
        /// </summary>
        internal static object Forget(JObject args)
        {
            var stone = Str(args, "stone");
            if (stone == null) throw new ToolStop("Pick a stone first.");
            return ToolKit.Run("Shape Builder: remove from the list", d =>
            {
                var (f, m) = Current(d, false);
                var stones = (JArray)m.Project["stones"];
                var s = stones.OfType<JObject>().FirstOrDefault(x => (string)x["stone"] == stone);
                if (s == null) return (object)new { removed = false };
                if ((bool?)s["notDrawn"] != true) throw new ToolStop("This stone is still in the drawing. Delete it in CorelDRAW first.");
                s.Remove();
                var conflicts = m.Project["conflicts"] as JArray ?? new JArray();
                conflicts.Add(new JObject { ["stone"] = stone, ["rev"] = s["rev"], ["at"] = s["at"], ["name"] = s["name"], ["what"] = "removed", ["piece"] = s["piece"]?.DeepClone(), ["types"] = s["types"]?.DeepClone(), ["keptAt"] = Now() });
                m.Project["conflicts"] = conflicts;
                Write(d, m.Project, NextRev(d), false);
                Log.Write("shape builder: project: " + (Str(s, "name") ?? stone) + " taken off the list");
                return new { removed = true };
            });
        }

        private static bool _started;

        /// <summary>Hooks Save once per CorelDRAW (DocumentEvents.Start), whether or not the Shape Builder is open.</summary>
        internal static void Start()
        {
            if (_started) return;
            _started = true;
            DocumentEvents.BeforeSave += (d, file) => BeforeSave(d);
        }
    }
}
