// Ported from the owner's sign-file converter (flexilib.js), 2026-12-12: FlexiSIGN / SAi Production Suite .fs
// documents (tested with FlexiSIGN 22). Layout (README-handoff.txt in the converter folder): OLE compound file ->
// "FlexiSIGN Contents/Page N/Objects" stream -> zlib chunks -> a tree of tagged objects. Read only; the embedded
// preview picture is not read here.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SignFiles
{
    internal static class FlexiFile
    {
        // ---- the tagged-field tree ----
        // object = u8 version, then fields to the end of the enclosing block
        // field  = u8 tag, uW length (counts the tag and length bytes too), data
        // list   = u16 count, then per item: u32 id, u32 classIndex, uW size, object, u16 0x900D end mark
        // W (the width of every length) is 4 or 8 bytes; fixed per stream and found by trying both.
        internal struct Field { public int Tag; public long S, E; }
        internal sealed class Fields { public int Ver; public List<Field> F; public Field? Get(int tag) { foreach (var f in F) if (f.Tag == tag) return f; return null; } }
        internal sealed class Item { public uint Id; public string Cls; public long S, E; }

        internal sealed class Tree
        {
            public readonly Raw B;
            public readonly int W, H;
            public readonly List<string> Classes;
            public Tree(Raw b, int w, List<string> classes) { B = b; W = w; H = 1 + w; Classes = classes; }

            public long Len(long o) { ulong v = W == 4 ? B.U32(o) : B.U64(o); return v > long.MaxValue / 2 ? -1 : (long)v; }
            public double Dbl(long o) => B.Dbl(o);
            public uint U32(long o) => B.U32(o);
            public ushort U16(long o) => B.U16(o);

            public Fields Read(long s, long e)
            {
                if (e - s < 1) return null;
                long o = s + 1;
                var output = new List<Field>();
                while (o < e)
                {
                    if (o + H > e) return null;
                    int t = B[o];
                    long l = Len(o + 1);
                    if (l < H || o + l > e) return null;
                    output.Add(new Field { Tag = t, S = o + H, E = o + l });
                    o += l;
                }
                return new Fields { Ver = B[s], F = output };
            }

            public List<Item> List(long s, long e)
            {
                if (e - s < 2) return null;
                int n = U16(s);
                long o = s + 2;
                var items = new List<Item>();
                for (int i = 0; i < n; i++)
                {
                    if (o + 8 + W > e) return null;
                    uint id = U32(o), c = U32(o + 4);
                    long z = Len(o + 8);
                    if (c >= Classes.Count || z < 0 || o + 8 + W + z > e) return null;
                    items.Add(new Item { Id = id, Cls = Classes[(int)c], S = o + 8 + W, E = o + 8 + W + z });
                    o += 8 + W + z;
                    if (o + 2 <= e && U16(o) == 0x900d) o += 2;
                    else if (i < n - 1) return null;
                }
                return o == e ? items : null;
            }

            /// <summary>One embedded object (a pen or brush inside a field): u32 id, u32 class, uW size, object, [0x900D].</summary>
            public bool IsSingle(long s, long e)
            {
                if (e - s < 8 + W) return false;
                uint c = U32(s + 4);
                long z = Len(s + 8);
                if (c >= Classes.Count || z < 0) return false;
                long o = s + 8 + W + z;
                if (o + 2 <= e && U16(o) == 0x900d) o += 2;
                return o == e;
            }

            public string Str(long s, long e)
            {
                if (e - s >= 4 && B[s] == 0xff && B[s + 1] == 0xfe && B[s + 2] == 0xff)
                {
                    int n = B[s + 3];
                    long o = s + 4;
                    if (n == 0xff) { n = U16(o); o += 2; }
                    if (o + 2 * n > B.Length) return null;
                    var ch = new char[n];
                    for (int i = 0; i < n; i++) ch[i] = (char)U16(o + 2 * i);
                    return new string(ch);
                }
                return null;
            }
        }

        static List<string> ClassTable(byte[] buf)
        {
            var names = new List<string>();
            for (int i = 0; i + 3 < buf.Length; i++)
            {
                if (buf[i] != 0xff || buf[i + 1] != 0xfe || buf[i + 2] != 0xff) continue;
                int n = buf[i + 3];
                if (i + 4 + 2 * n > buf.Length) break;
                names.Add(Encoding.Unicode.GetString(buf, i + 4, 2 * n));
                i += 3 + 2 * n;
            }
            return names;
        }

        /// <summary>One zlib chunk (2 header bytes, raw deflate, 4 checksum bytes) added to <paramref name="dst"/>;
        /// returns its unpacked length.</summary>
        static long Inflate(byte[] b, int s, int len, Raw dst, byte[] tmp)
        {
            long n = 0;
            using (var src = new MemoryStream(b, s + 2, len - 2))
            using (var z = new DeflateStream(src, CompressionMode.Decompress))
            {
                int r;
                while ((r = z.Read(tmp, 0, tmp.Length)) > 0) { dst.Write(tmp, 0, r); n += r; }
            }
            return n;
        }

        // an Objects stream: u8 version, field 2 = u32 totalRawSize, u32 chunkSize, then chunks of { u32 zSize, zlib data }
        static (Raw Raw, int W) UnpackObjects(byte[] buf)
        {
            foreach (var W in new[] { 4, 8 })
            {
                if (buf.Length < 2 + W || buf[1] != 2) break;
                long l = W == 4 ? BitConverter.ToUInt32(buf, 2) : (long)BitConverter.ToUInt64(buf, 2);
                if (l < 1 + W || 1 + l > buf.Length) continue;
                int e = (int)(1 + l), o = 2 + W;
                uint total = BitConverter.ToUInt32(buf, o), chunk = BitConverter.ToUInt32(buf, o + 4);
                o += 8;
                var raw = new Raw();
                var tmp = new byte[1 << 16];
                bool ok = true;
                while (o < e)
                {
                    int z = (int)BitConverter.ToUInt32(buf, o);
                    if (z < 2 || o + 4 + z > e || buf[o + 4] != 0x78) { ok = false; break; }
                    if (Inflate(buf, o + 4, z, raw, tmp) > chunk) throw new InvalidDataException("object data chunk larger than the chunk size");
                    o += 4 + z;
                }
                if (!ok || o != e) continue;
                // every chunk unpacks to a full chunk size; the last one is padded, so cut to the stated total
                if (raw.Length < total) throw new InvalidDataException("object data shorter than stated");
                raw.Cut(total);
                return (raw, W);
            }
            throw new InvalidDataException("object stream not understood");
        }

        // ---- the object model ----
        // Every drawable object starts with a base chain: field 0 holds the parent class's data.
        // AObject: #1 flags, #2 name; AGeometry: #0 AObject, #1 matrix[6]
        static (string Name, double[] M) BaseInfo(Tree T, long s, long e)
        {
            string name = null;
            double[] M = null;
            long cs = s, ce = e;
            int guard = 0;
            bool more = true;
            while (more && guard++ < 12)
            {
                var F = T.Read(cs, ce);
                if (F == null) break;
                foreach (var f in F.F)
                {
                    if (f.Tag == 2 && name == null) { var st = T.Str(f.S, f.E); if (st != null) name = st; }
                    if (f.Tag == 1 && f.E - f.S == 48 && M == null) M = Enumerable.Range(0, 6).Select(i => T.Dbl(f.S + 8 * i)).ToArray();
                }
                var f0 = F.Get(0);
                more = f0 != null && f0.Value.E > f0.Value.S;
                if (more) { cs = f0.Value.S; ce = f0.Value.E; }
            }
            return (name, M);
        }

        struct Node { public int K; public double X, Y, Ix, Iy, Ox, Oy; }

        // AEditPath: field 3 = [inline geometry fields] + u32 nodeCount + nodes of 49 bytes:
        // u8 kind, f64 x, y, inDx, inDy, outDx, outDy (inches, absolute page coordinates)
        static List<Node> EditPath(Tree T, long s, long e)
        {
            var F = T.Read(s, e) ?? throw new InvalidDataException("AEditPath not understood");
            var f3 = F.Get(3) ?? throw new InvalidDataException("AEditPath has no node data");
            var b = T.B;
            long o = f3.S + 1;
            int nf = 0;
            while (nf < 8)
            {
                if (o + 4 <= f3.E)
                {
                    long n = T.U32(o);
                    if (o + 4 + 49 * n == f3.E && nf >= 3)
                    {
                        var nodes = new List<Node>();
                        long p = o + 4;
                        for (long i = 0; i < n; i++, p += 49)
                            nodes.Add(new Node { K = b[p], X = T.Dbl(p + 1), Y = T.Dbl(p + 9), Ix = T.Dbl(p + 17), Iy = T.Dbl(p + 25), Ox = T.Dbl(p + 33), Oy = T.Dbl(p + 41) });
                        return nodes;
                    }
                }
                if (o + T.H > f3.E) break;
                long l = T.Len(o + 1);
                if (l < T.H) break;
                o += l;
                nf++;
            }
            throw new InvalidDataException("AEditPath node data not found");
        }

        // APath: #1 = u32 pointCount, u32 segmentCount; #2 = f64 x, y (start) then per segment u32 kind + points:
        // 2 = line (1 point), 4 = cubic (3 points), 1 = move (1 point); #3 u8 flags (2 = closed)
        static (List<Sub> Subs, int Flags) PlainPath(Tree T, long s, long e)
        {
            var F = T.Read(s, e) ?? throw new InvalidDataException("APath not understood");
            var f1 = F.Get(1) ?? throw new InvalidDataException("APath has no counts");
            var f2 = F.Get(2) ?? throw new InvalidDataException("APath has no points");
            var f3 = F.Get(3);
            long nseg = T.U32(f1.S + 4);
            long o = f2.S;
            P Pt() { var p = new P(T.Dbl(o), T.Dbl(o + 8)); o += 16; return p; }
            var subs = new List<Sub>();
            var cur = new Sub { Start = Pt() };
            for (long i = 0; i < nseg; i++)
            {
                if (o + 4 > f2.E) throw new InvalidDataException("APath data length mismatch");
                uint k = T.U32(o); o += 4;
                if (k == 2) cur.Segs.Add(Seg.Line(Pt()));
                else if (k == 4) { var c1 = Pt(); var c2 = Pt(); cur.Segs.Add(Seg.Cubic(c1, c2, Pt())); }
                else if (k == 1) { subs.Add(cur); cur = new Sub { Start = Pt() }; }
                else throw new InvalidDataException("APath segment kind " + k);
            }
            subs.Add(cur);
            if (o != f2.E) throw new InvalidDataException("APath data length mismatch");
            return (subs, f3 != null ? T.B[f3.Value.S] : 0);
        }

        // ARectangle: #0 geometry (#1 matrix), #1 { #1 f64 width, f64 height, ... }
        static Sub Rectangle(Tree T, long s, long e)
        {
            var F = T.Read(s, e);
            var M = BaseInfo(T, s, e).M ?? new double[] { 1, 0, 0, 1, 0, 0 };
            var f1 = F?.Get(1) ?? throw new InvalidDataException("ARectangle not understood");
            var G = T.Read(f1.S, f1.E);
            var g1 = G?.Get(1) ?? throw new InvalidDataException("ARectangle has no size");
            double w = T.Dbl(g1.S), h = T.Dbl(g1.S + 8);
            P Ap(double x, double y) => new P(M[0] * x + M[2] * y + M[4], M[1] * x + M[3] * y + M[5]);
            var r = new Sub { Start = Ap(0, 0), Closed = true };
            r.Segs.Add(Seg.Line(Ap(w, 0)));
            r.Segs.Add(Seg.Line(Ap(w, h)));
            r.Segs.Add(Seg.Line(Ap(0, h)));
            r.Segs.Add(Seg.Line(Ap(0, 0)));
            return r;
        }

        // ---- the object tree into shapes ----
        // Which children to follow (field paths of lists, see README-handoff.txt):
        //   ALayer 0.0.1.2, AGroup 0.1.2                          -> children
        //   AComposite / ACombineWeld / ACombineXor / AMask        -> result 0.1.0.2 if present, else sources 0.0.0.1.2
        //   AInOutline                                             -> sources 0.0.0.1.2 and the outline result 0.1.0.2
        //   AText 19.0.2, AArcText 0.19.0.2                        -> the saved letter outlines
        static void FindLists(Tree T, long s, long e, string p, List<(string Path, List<Item> Items)> output)
        {
            var F = T.Read(s, e);
            if (F == null) return;
            foreach (var f in F.F)
            {
                var li = T.List(f.S, f.E);
                if (li != null) { output.Add((p + f.Tag, li)); continue; }
                if (T.IsSingle(f.S, f.E)) continue;
                FindLists(T, f.S, f.E, p + f.Tag + ".", output);
            }
        }

        static readonly HashSet<string> Skip = new HashSet<string> { "APen", "ASolidBrush", "APatternBrush", "NULL", "AGlyph", "AGuideLine", "AGridLayer", "AGuideLayer", "ASubstrateLayer" };

        internal static List<SignShape> Read(byte[] file, ICollection<string> notes)
        {
            var c = new Cfb(file);
            var ct = c.Read("FlexiSIGN Contents/Index/ClassTable") ?? throw new InvalidDataException("not a FlexiSIGN document (no FlexiSIGN Contents)");
            var classes = ClassTable(ct);

            // layer names: Reference/ALayerItem Data, field 2 = list of layer items (id, name)
            var layerNames = new Dictionary<uint, string>();
            var li = c.Read("FlexiSIGN Contents/Reference/ALayerItem Data");
            if (li != null)
                foreach (var W in new[] { 4, 8 })
                {
                    var LT = new Tree(Raw.From(li), W, classes);
                    var LF = LT.Read(0, li.Length);
                    var f2 = LF?.Get(2);
                    var items = f2 != null ? LT.List(f2.Value.S, f2.Value.E) : null;
                    if (items == null) continue;
                    foreach (var it in items) { var n = BaseInfo(LT, it.S, it.E).Name; if (n != null) layerNames[it.Id] = n; }
                    break;
                }

            var pages = c.Paths.Where(p => Regex.IsMatch(p, @"^FlexiSIGN Contents/Page \d+/Objects$"))
                .OrderBy(p => int.Parse(Regex.Match(p, @"Page (\d+)").Groups[1].Value)).ToList();
            var shapes = new List<SignShape>();
            foreach (var pagePath in pages)
            {
                var (raw, w) = UnpackObjects(c.Read(pagePath));
                var T = new Tree(raw, w, classes);

                string LayerOf(long s, long e)
                {
                    var F = T.Read(s, e);
                    var f1 = F?.Get(1);
                    long id = f1 != null && f1.Value.E - f1.Value.S == 4 ? T.U32(f1.Value.S) : -1;
                    return id >= 0 && layerNames.TryGetValue((uint)id, out var n) ? n : "Layer " + id;
                }

                int depth = 0;
                void Visit(Item it, string layer)
                {
                    var cls = it.Cls;
                    if (Skip.Contains(cls) || cls.EndsWith("Run", StringComparison.Ordinal)) return;
                    if (++depth > 200) { depth--; return; }
                    try
                    {
                        if (cls == "AEditPath")
                        {
                            var n = EditPath(T, it.S, it.E);
                            if (n.Count < 2) return;
                            Seg SegOf(Node a, Node b) => b.K == 1
                                ? Seg.Cubic(new P(a.X + a.Ox, a.Y + a.Oy), new P(b.X + b.Ix, b.Y + b.Iy), new P(b.X, b.Y))
                                : Seg.Line(new P(b.X, b.Y));
                            var sub = new Sub { Start = new P(n[0].X, n[0].Y), Closed = !(n.Count == 2 && n[0].K == 0) };
                            for (int i = 1; i < n.Count; i++) sub.Segs.Add(SegOf(n[i - 1], n[i]));
                            if (sub.Closed) sub.Segs.Add(SegOf(n[n.Count - 1], n[0]));
                            shapes.Add(new SignShape(layer, sub));
                            return;
                        }
                        if (cls == "APath")
                        {
                            var (subs, flags) = PlainPath(T, it.S, it.E);
                            bool closed = (flags & 2) != 0;
                            foreach (var sp in subs) sp.Closed = closed;
                            shapes.Add(new SignShape(layer, subs.ToArray()));
                            return;
                        }
                        if (cls == "ARectangle") { shapes.Add(new SignShape(layer, Rectangle(T, it.S, it.E))); return; }
                        if (cls.EndsWith("Bitmap", StringComparison.Ordinal)) { notes.Add("pictures (bitmaps) left out"); return; }
                        if (cls.StartsWith("ADimension", StringComparison.Ordinal)) { notes.Add("dimension lines left out"); return; }

                        var L = new List<(string Path, List<Item> Items)>();
                        FindLists(T, it.S, it.E, "", L);
                        List<Item> At(string p) { foreach (var x in L) if (x.Path == p) return x.Items; return null; }
                        List<Item> kids;
                        if (cls == "AText" || cls == "AArcText")
                        {
                            var x = L.FirstOrDefault(q => Regex.IsMatch(q.Path, @"(^|\.)19\.0\.2$"));
                            kids = x.Items ?? new List<Item>();
                            if (kids.Count == 0)
                            {
                                // AGlyph field 1 = u16 character; a blank text box has no outline and needs no note
                                var g = L.FirstOrDefault(q => Regex.IsMatch(q.Path, @"(^|\.)0\.0\.1\.2$|^0\.0\.0\.1\.2$"));
                                var chars = new StringBuilder();
                                if (g.Items != null)
                                    foreach (var gi in g.Items.Where(q => q.Cls == "AGlyph"))
                                    {
                                        var gf = T.Read(gi.S, gi.E)?.Get(1);
                                        if (gf != null) chars.Append((char)T.U16(gf.Value.S));
                                    }
                                var words = chars.ToString().Trim();
                                if (words.Length > 0) notes.Add("text \"" + words + "\" has no saved outline (left out)");
                            }
                        }
                        else if (cls == "AInOutline") kids = (At("0.0.0.1.2") ?? new List<Item>()).Concat(At("0.1.0.2") ?? new List<Item>()).ToList();
                        else kids = At("0.1.0.2") ?? At("0.0.0.1.2") ?? At("0.1.2") ?? At("0.0.1.2") ?? At("0.0.0.0.1.2");
                        if (kids == null) { notes.Add(cls + " left out"); return; }
                        var nm = cls == "ALayer" ? LayerOf(it.S, it.E) : layer;
                        foreach (var k in kids) Visit(k, nm);
                    }
                    finally { depth--; }
                }

                // page root: field 0 = the group-like root whose list holds the layers
                var R = new List<(string Path, List<Item> Items)>();
                FindLists(T, 0, T.B.Length, "", R);
                if (R.Count == 0) continue;
                foreach (var it in R[0].Items) Visit(it, "Layer");
            }
            return shapes;
        }
    }
}
