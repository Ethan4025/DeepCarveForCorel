// Ported from the owner's sign-file converter (scv.js), 2026-12-12: CASmate / ScanVec .scv documents.
// "z6~1" and "#z9A": header (u16 at offset 6 = its length), then records u16 type, u16 length (incl. these 4 bytes).
// A path: 0x03 header (f32 start x, y at +24/+28), 0x13 matrix (f32 a b c d e f), 0x05 vertices (f32 x, y, bulge of
// the side ARRIVING at the vertex, sign reversed from DXF), 0x04 end. Millimetres, y up.
// Live text (0x0D font, 0x06 begin, 0x09 character, 0x07 end) has no outlines: it is listed in the notes.
// "SCANVEC!" (oldest): header (u16 at offset 10 = its length), then f32 x, y, bulge triples; bulge 7777.7 starts a path.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SignFiles
{
    internal static class ScvFile
    {
        const double MM = 1 / 25.4;

        internal static List<SignShape> Read(byte[] b, ICollection<string> notes)
        {
            if (b.Length < 12) throw new InvalidDataException("file too short");
            var latin = Encoding.GetEncoding(28591);
            if (latin.GetString(b, 0, 8) == "SCANVEC!") return ReadOld(b, notes);
            var magic = latin.GetString(b, 0, 4);
            if (magic != "z6~1" && magic != "#z9A")
                throw new InvalidDataException("CASmate file version \"" + new string(magic.Select(ch => ch >= ' ' && ch <= '~' ? ch : '?').ToArray()) + "\" is not supported yet");

            var shapes = new List<SignShape>();
            int o = BitConverter.ToUInt16(b, 6);
            Sub cur = null;
            P? last = null, pt = null;
            var M = new float[] { 1, 0, 0, 1, 0, 0 };
            StringBuilder text = null;
            string font = "";
            var words = new List<string>();
            P Tf(double x, double y) => new P((M[0] * x + M[2] * y + M[4]) * MM, (M[1] * x + M[3] * y + M[5]) * MM);
            void Finish()
            {
                if (cur != null && cur.Segs.Count > 0)
                {
                    cur.Closed = P.Dist(cur.End, cur.Start) < 1e-6;
                    shapes.Add(new SignShape("CASmate", cur));
                }
                cur = null;
            }
            float F(int at) => BitConverter.ToSingle(b, at);
            while (o + 4 <= b.Length)
            {
                int t = BitConverter.ToUInt16(b, o), l = BitConverter.ToUInt16(b, o + 2);
                if (l < 4 || o + l > b.Length) { notes.Add("file ends in an unreadable record; the rest is left out"); break; }
                if (t == 0x03 && l >= 44) { Finish(); M = new float[] { 1, 0, 0, 1, 0, 0 }; pt = new P(F(o + 24), F(o + 28)); }
                else if (t == 0x13 && l >= 28 && pt != null) M = Enumerable.Range(0, 6).Select(i => F(o + 4 + 4 * i)).ToArray();
                else if (t == 0x05 && l >= 16 && pt != null)
                {
                    double x = F(o + 4), y = F(o + 8), bu = F(o + 12);
                    if (cur == null) { cur = new Sub { Start = Tf(pt.Value.X, pt.Value.Y) }; last = pt; }
                    double det = M[0] * M[3] - M[1] * M[2];
                    var from = Tf(last.Value.X, last.Value.Y);
                    cur.Segs.AddRange(SignGeom.BulgeSegs(from, Tf(x, y), -bu * Math.Sign(det == 0 ? 1 : det)));
                    last = new P(x, y);
                }
                else if (t == 0x04) { Finish(); pt = null; }
                else if (t == 0x0d) { var f = l > 6 ? latin.GetString(b, o + 6, l - 6) : ""; font = f.StartsWith("@") ? "" : f.Trim('\0', ' '); }
                else if (t == 0x06) text = new StringBuilder();
                else if (t == 0x09 && text != null && l >= 6) { int ch = BitConverter.ToUInt16(b, o + 4); text.Append(ch == 0xfffd ? ' ' : (char)ch); }
                else if (t == 0x07 && text != null) { var w = text.ToString().Trim(); if (w.Length > 0) words.Add(w); text = null; }
                o += l;
            }
            Finish();
            if (words.Count > 0)
                notes.Add("text in CASmate font" + (font.Length > 0 ? " \"" + font + "\"" : "") + " has no saved outlines (left out): "
                    + string.Join(", ", words.Select(w => "\"" + w + "\"")));
            return shapes;
        }

        static List<SignShape> ReadOld(byte[] b, ICollection<string> notes)
        {
            var shapes = new List<SignShape>();
            Sub cur = null;
            P last = default;
            void Finish()
            {
                if (cur != null && cur.Segs.Count > 0)
                {
                    var e = cur.End;
                    // some files start a loop with an extra lead-in point: the loop closes on its second point
                    if (cur.Segs.Count > 2 && P.Dist(e, cur.Start) > 1e-6 && P.Dist(e, cur.Segs[0].To) < 1e-6)
                    {
                        cur.Start = cur.Segs[0].To;
                        cur.Segs.RemoveAt(0);
                    }
                    cur.Closed = P.Dist(cur.End, cur.Start) < 1e-6;
                    shapes.Add(new SignShape("CASmate", cur));
                }
                cur = null;
            }
            for (int o = BitConverter.ToUInt16(b, 10); o + 12 <= b.Length; o += 12)
            {
                double x = BitConverter.ToSingle(b, o) * MM, y = BitConverter.ToSingle(b, o + 4) * MM, bu = BitConverter.ToSingle(b, o + 8);
                if (Math.Abs(bu - 7777.7) < 0.1) { Finish(); cur = new Sub { Start = new P(x, y) }; last = cur.Start; continue; }
                if (cur == null || double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y) || Math.Abs(bu) > 1000)
                {
                    notes.Add("unreadable data in this old ScanVec file was skipped");
                    continue;
                }
                var to = new P(x, y);
                cur.Segs.AddRange(SignGeom.BulgeSegs(last, to, -bu));
                last = to;
            }
            Finish();
            return shapes;
        }
    }
}
