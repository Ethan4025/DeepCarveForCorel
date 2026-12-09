// Copied from Documents\Monu-Cad Converted\Monu-Cad Converter App\src\MonuCad.Core (owner's own code). Keep the two copies the same.
// Reader for Monu-Cad "MCD2" files: .mcd drawings, .mcc emblems/components, .fnt lettering fonts.
//
// File layout
//   0x00  10 bytes   gzip-like header (1F 8B 08 ...)
//   0x0A  "MCD2\0"
//   0x0F  u8         kind: 7 = drawing, 3 = component (.mcc), 5 = font (.fnt)
//   0x10  4 x f32    bounding box xmin, ymin, xmax, ymax (inches)
//   0x20  u32 n      length of the creator string, then n bytes ("Created with MONU-CAD ...")
//   ...   raw deflate stream (no zlib header) = the drawing data
//
// The inflated data has a 0x100-byte header we do not need, then an MFC CArchive object stream
// (the format MFC's CObject::Serialize writes):
//   u16 tag  0x0000          null object
//            0xFFFF          new class: u16 schema, u16 name length, name; then the object's own data
//            0x8000 | index  another object of a class seen before (index = its slot)
//            other           reference back to an object already read (its slot)
//            0x7FFF          a u32 tag follows (for big files)
//   Every new class and every object takes the next slot (slot 0 is null).
//   Counts are u16, or 0xFFFF then u32. CStrings are u8 length, or 0xFF + u16, or 0xFF + 0xFFFF + u32.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace MonuCad
{
    public struct Pt
    {
        public double X, Y;
        public Pt(double x, double y) { X = x; Y = y; }
    }

    public abstract class McdRecord { public string Cls; }

    /// <summary>CLine (polyline), CArc (start, middle, end point) or CCircle (centre, point on circle).</summary>
    public sealed class McdShape : McdRecord
    {
        public uint A, P1, P2;
        public List<Pt> Pts = new List<Pt>();
    }

    /// <summary>A named group of shapes: an emblem in a drawing, a whole .mcc, or one letter of a font.</summary>
    public sealed class McdComponentDef : McdRecord
    {
        public double[] Bbox = new double[4];
        public List<McdRecord> Items = new List<McdRecord>();
        public string Name = "";
    }

    /// <summary>Places a component definition (by name) at X,Y with rotation (degrees) and scale.</summary>
    public sealed class McdComponentPlace : McdRecord
    {
        public uint U0, U1;
        public double X, Y, Rot, Sx, Sy;
        public string Name = "";
    }

    /// <summary>A block of lettering (one or more lines of text in Monu-Cad fonts).</summary>
    public sealed class McdKernGroup : McdRecord
    {
        public uint A, Ver;
        public double X, Y;
        public List<double> Mid = new List<double>();
        /// <summary>P[0] side margin, P[2] fixed frame width (0 = fit), P[3] top/bottom margin.</summary>
        public double[] P = new double[5];
        /// <summary>The raw bits of P[4]: 1 = draw a frame around the lettering.</summary>
        public uint FrameBits;
        public uint Flag, Z1, Z2;
        public List<McdLetterLine> Lines = new List<McdLetterLine>();
        public bool FrameOn => FrameBits == 1;
    }

    public sealed class McdLetterLine
    {
        /// <summary>Pre[12] extra letter spacing on arched lines, Pre[13] arc radius.</summary>
        public double[] Pre = new double[15];
        /// <summary>C centre, L left, R right, S split at the dash (dates), A arched.</summary>
        public char Just;
        public string Text = "";
        /// <summary>V[4] letter height, V[6] gap below the line, V[7] split separation.</summary>
        public double[] V = new double[9];
        public string Font = "", Font2 = "";
        public byte Tail;
        public double Height => V[4];
        public double Gap => V[6];
    }

    public sealed class McdFile
    {
        public int Kind;               // 7 drawing, 3 component, 5 font
        public double[] Bbox = new double[4];
        public string Creator = "";
        public List<McdRecord> Defs = new List<McdRecord>();
        public List<McdRecord> Items = new List<McdRecord>();
        public int End, Len;           // End == Len means every byte was understood

        public bool FullyRead => End == Len;

        public static McdFile Load(string path) => Parse(File.ReadAllBytes(path));

        public static McdFile Parse(byte[] b)
        {
            if (b.Length < 0x24 || b[0] != 0x1F || Latin1(b, 10, 4) != "MCD2")
                throw new InvalidDataException("Not a Monu-Cad MCD2 file");
            var f = new McdFile { Kind = b[15] };
            for (int i = 0; i < 4; i++) f.Bbox[i] = BitConverter.ToSingle(b, 16 + 4 * i);
            int slen = (int)BitConverter.ToUInt32(b, 0x20);
            f.Creator = Latin1(b, 0x24, slen);
            byte[] raw;
            using (var src = new MemoryStream(b, 0x24 + slen, b.Length - 0x24 - slen))
            using (var z = new DeflateStream(src, CompressionMode.Decompress))
            using (var dst = new MemoryStream())
            {
                z.CopyTo(dst);
                raw = dst.ToArray();
            }
            var r = new Reader(raw, 0x100);
            if (f.Kind == 7)
            {
                int nd = r.Cnt(); f.Defs = r.List(nd);
                int n = r.Cnt(); f.Items = r.List(n);
            }
            else
            {
                int n = r.Cnt(); f.Defs = r.List(n);
            }
            f.End = r.Pos; f.Len = raw.Length;
            return f;
        }

        internal static string Latin1(byte[] b, int o, int n)
        {
            var sb = new StringBuilder(n);
            for (int i = 0; i < n && o + i < b.Length; i++) sb.Append((char)b[o + i]);
            return sb.ToString();
        }

        sealed class ClassSlot { public string Name; }

        sealed class Reader
        {
            readonly byte[] b;
            public int Pos;
            readonly List<object> objs = new List<object> { null };

            public Reader(byte[] data, int start) { b = data; Pos = start; }

            void Need(int n) { if (Pos + n > b.Length) throw new InvalidDataException("Unexpected end of data at 0x" + Pos.ToString("x")); }
            public byte U8() { Need(1); return b[Pos++]; }
            public ushort U16() { Need(2); var v = BitConverter.ToUInt16(b, Pos); Pos += 2; return v; }
            public uint U32() { Need(4); var v = BitConverter.ToUInt32(b, Pos); Pos += 4; return v; }
            public double F32() { Need(4); var v = BitConverter.ToSingle(b, Pos); Pos += 4; return v; }
            public int Cnt() { int n = U16(); return n == 0xFFFF ? (int)U32() : n; }
            public string Str()
            {
                int n = U8();
                if (n == 0xFF) { n = U16(); if (n == 0xFFFF) n = (int)U32(); }
                Need(n);
                var s = Latin1(b, Pos, n); Pos += n; return s;
            }

            public List<McdRecord> List(int n)
            {
                var a = new List<McdRecord>(n);
                for (int i = 0; i < n; i++) a.Add(Obj());
                return a;
            }

            public McdRecord Obj()
            {
                int at = Pos;
                uint tag = U16();
                if (tag == 0) return null;
                if (tag == 0x7FFF) tag = U32();
                string cls;
                if (tag == 0xFFFF)
                {
                    U16(); // schema
                    int n = U16();
                    Need(n);
                    cls = Latin1(b, Pos, n); Pos += n;
                    objs.Add(new ClassSlot { Name = cls });
                }
                else if ((tag & 0x8000) != 0)
                {
                    int ci = (int)(tag & 0x7FFF);
                    cls = ci < objs.Count ? (objs[ci] as ClassSlot)?.Name : null;
                    if (cls == null) throw new InvalidDataException("Bad class index at 0x" + at.ToString("x"));
                }
                else
                {
                    if (tag >= objs.Count || !(objs[(int)tag] is McdRecord rec)) throw new InvalidDataException("Bad object reference at 0x" + at.ToString("x"));
                    return rec;
                }
                int idx = objs.Count; objs.Add(null);
                McdRecord o = ReadBody(cls, at);
                o.Cls = cls;
                objs[idx] = o;
                return o;
            }

            McdRecord ReadBody(string cls, int at)
            {
                switch (cls)
                {
                    case "CLine":
                    case "CArc":
                    case "CCircle":
                    {
                        var s = new McdShape { A = U32() };
                        uint n = U32();
                        if (n > 100000) throw new InvalidDataException("Bad point count at 0x" + at.ToString("x"));
                        for (int i = 0; i < n; i++) { double x = F32(), y = F32(); s.Pts.Add(new Pt(x, y)); }
                        s.P1 = U32(); s.P2 = U32();
                        return s;
                    }
                    case "CComponentDefinition":
                    {
                        var d = new McdComponentDef();
                        for (int i = 0; i < 4; i++) d.Bbox[i] = F32();
                        int n = Cnt();
                        d.Items = List(n);
                        d.Name = Str();
                        return d;
                    }
                    case "CComponentPlace":
                    {
                        var p = new McdComponentPlace { U0 = U32(), U1 = U32() };
                        p.X = F32(); p.Y = F32(); p.Rot = F32(); p.Sx = F32(); p.Sy = F32();
                        p.Name = Str();
                        return p;
                    }
                    case "CKernGroup":
                    {
                        var g = new McdKernGroup { A = U32(), Ver = U32() };
                        if (g.Ver < 3 || g.Ver > 20) throw new InvalidDataException("Unknown lettering version " + g.Ver);
                        g.X = F32(); g.Y = F32();
                        // the header grows by 8 bytes per version above 4; its last 36 bytes are p[0..4], flag, z1, z2, line count
                        int h = 76 + 8 * ((int)g.Ver - 4);
                        for (int q = 16; q < h - 36; q += 4) g.Mid.Add(F32());
                        for (int i = 0; i < 4; i++) g.P[i] = F32();
                        g.FrameBits = U32();
                        g.P[4] = BitConverter.ToSingle(BitConverter.GetBytes(g.FrameBits), 0);
                        g.Flag = U32(); g.Z1 = U32(); g.Z2 = U32();
                        uint lines = U32();
                        if (lines > 500) throw new InvalidDataException("Bad lettering line count");
                        for (int i = 0; i < lines; i++)
                        {
                            var L = new McdLetterLine();
                            for (int q = 0; q < 15; q++) L.Pre[q] = F32();
                            L.Just = (char)U8();
                            L.Text = Str();
                            for (int q = 0; q < 9; q++) L.V[q] = F32();
                            L.Font = Str(); L.Font2 = Str();
                            L.Tail = U8();
                            g.Lines.Add(L);
                        }
                        return g;
                    }
                    default:
                        throw new InvalidDataException("Unknown Monu-Cad record type \"" + cls + "\" at 0x" + at.ToString("x"));
                }
            }
        }
    }
}
