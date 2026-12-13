// Ported from the owner's sign-file converter (eps.js), 2026-12-12: EPS outlines as Gerber OMEGA ("GSP EPS Export",
// Illustrator 5 format), Adobe Illustrator 8-13, ScanVec CASmate and FlexiSIGN export them, or plain PostScript.
// Not a PostScript interpreter: it reads the path operators of each dialect plus gsave/grestore and
// concat/translate/scale/rotate. Points, 72 per inch.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SignFiles
{
    internal static class EpsFile
    {
        const double PT = 1.0 / 72;

        static string PostScriptPart(byte[] buf)
        {
            var latin = Encoding.GetEncoding(28591);
            // DOS EPS binary header: C5 D0 D3 C6, u32 psStart, u32 psLength, ...
            if (buf.Length >= 12 && BitConverter.ToUInt32(buf, 0) == 0xC6D3D0C5)
            {
                long s = BitConverter.ToUInt32(buf, 4), l = BitConverter.ToUInt32(buf, 8);
                if (s >= buf.Length) return "";
                return latin.GetString(buf, (int)s, (int)Math.Min(l, buf.Length - s));
            }
            return latin.GetString(buf);
        }

        static bool IsDelim(char c) => char.IsWhiteSpace(c) || c == '(' || c == ')' || c == '<' || c == '>' || c == '[' || c == ']' || c == '{' || c == '}' || c == '/' || c == '%';

        static readonly Regex BeginRes = new Regex(@"^%+(BeginProlog|BeginProcSet|BeginResource|BeginFont)", RegexOptions.IgnoreCase);
        static readonly Regex EndRes = new Regex(@"^%+End(Prolog|ProcSet|Resource|Font)", RegexOptions.IgnoreCase);
        static readonly Regex BeginSetup = new Regex(@"^%+BeginSetup", RegexOptions.IgnoreCase);
        static readonly Regex EndSetup = new Regex(@"^%+EndSetup", RegexOptions.IgnoreCase);
        static readonly Regex BeginNP = new Regex(@"^%AI5_Begin_NonPrinting");
        static readonly Regex EndNP = new Regex(@"^%AI5_End_NonPrinting");
        static readonly Regex BeginData = new Regex(@"^%%BeginData:\s*(\d+)\s+\w+\s+Bytes", RegexOptions.IgnoreCase);

        internal static List<SignShape> Read(byte[] file, ICollection<string> notes)
        {
            var txt = PostScriptPart(file);
            var creator = Regex.Match(txt, @"%%Creator:\s*([^\r\n]*)").Groups[1].Value;
            var head = txt.Length > 20000 ? txt.Substring(0, 20000) : txt;
            string dialect = Regex.IsMatch(creator, "CASmate", RegexOptions.IgnoreCase) ? "casmate"
                : Regex.IsMatch(head, @"%AI\d_|Illustrator|Gerber|Omega", RegexOptions.IgnoreCase) ? "ai" : "ps";

            var shapes = new List<SignShape>();
            string layer = "EPS";
            var M = new double[] { 1, 0, 0, 1, 0, 0 };
            var stack = new Stack<double[]>();
            var ops = new List<double>();
            var subs = new List<Sub>();
            Sub cur = null;
            P? cp = null;

            P T(double x, double y) => new P((M[0] * x + M[2] * y + M[4]) * PT, (M[1] * x + M[3] * y + M[5]) * PT);
            void MoveTo(double x, double y) { if (cur != null && cur.Segs.Count > 0) subs.Add(cur); cp = new P(x, y); cur = new Sub { Start = T(x, y) }; }
            void LineTo(double x, double y) { if (cur == null) MoveTo(x, y); else { cur.Segs.Add(Seg.Line(T(x, y))); cp = new P(x, y); } }
            void CurveTo(double a, double b, double c, double d, double e, double f)
            {
                if (cur == null) MoveTo(a, b);
                cur.Segs.Add(Seg.Cubic(T(a, b), T(c, d), T(e, f)));
                cp = new P(e, f);
            }
            void CloseSub() { if (cur != null) { cur.Closed = true; if (cur.Segs.Count > 0) subs.Add(cur); cur = null; cp = null; } }
            void Paint(bool close)
            {
                if (cur != null && cur.Segs.Count > 0) { if (close) cur.Closed = true; subs.Add(cur); }
                cur = null; cp = null;
                if (subs.Count > 0) shapes.Add(new SignShape(layer, subs.ToArray()));
                subs = new List<Sub>();
            }
            void Discard() { cur = null; cp = null; subs = new List<Sub>(); }
            double[] Mul(double[] A, double[] B) => new[]
            {
                A[0] * B[0] + A[1] * B[2], A[0] * B[1] + A[1] * B[3], A[2] * B[0] + A[3] * B[2], A[2] * B[1] + A[3] * B[3],
                A[4] * B[0] + A[5] * B[2] + B[4], A[4] * B[1] + A[5] * B[3] + B[5]
            };
            double[] Need(int k)
            {
                if (ops.Count < k) return null;
                var a = ops.GetRange(ops.Count - k, k).ToArray();
                ops.RemoveRange(ops.Count - k, k);
                return a;
            }
            const string TextNote = "text that was not turned into outlines is left out", PicNote = "pictures (bitmaps) left out";

            var table = new Dictionary<string, Action>(StringComparer.Ordinal)
            {
                ["moveto"] = () => { var a = Need(2); if (a != null) MoveTo(a[0], a[1]); },
                ["lineto"] = () => { var a = Need(2); if (a != null) LineTo(a[0], a[1]); },
                ["curveto"] = () => { var a = Need(6); if (a != null) CurveTo(a[0], a[1], a[2], a[3], a[4], a[5]); },
                ["rlineto"] = () => { var a = Need(2); if (a != null && cp != null) LineTo(cp.Value.X + a[0], cp.Value.Y + a[1]); },
                ["rmoveto"] = () => { var a = Need(2); if (a != null && cp != null) MoveTo(cp.Value.X + a[0], cp.Value.Y + a[1]); },
                ["rcurveto"] = () =>
                {
                    var a = Need(6);
                    if (a != null && cp != null) { var c = cp.Value; CurveTo(c.X + a[0], c.Y + a[1], c.X + a[2], c.Y + a[3], c.X + a[4], c.Y + a[5]); }
                },
                ["closepath"] = CloseSub,
                ["fill"] = () => Paint(true), ["eofill"] = () => Paint(true), ["stroke"] = () => Paint(false),
                ["newpath"] = Discard, ["clip"] = () => { }, ["eoclip"] = () => { },
                ["gsave"] = () => stack.Push((double[])M.Clone()), ["grestore"] = () => { if (stack.Count > 0) M = stack.Pop(); },
                ["translate"] = () => { var a = Need(2); if (a != null) M = Mul(new[] { 1, 0, 0, 1, a[0], a[1] }, M); },
                ["scale"] = () => { var a = Need(2); if (a != null) M = Mul(new[] { a[0], 0, 0, a[1], 0, 0 }, M); },
                ["rotate"] = () =>
                {
                    var a = Need(1);
                    if (a != null) { double t = a[0] * Math.PI / 180; M = Mul(new[] { Math.Cos(t), Math.Sin(t), -Math.Sin(t), Math.Cos(t), 0, 0 }, M); }
                },
                ["concat"] = () => { var a = Need(6); if (a != null) M = Mul(a, M); },
                ["show"] = () => notes.Add(TextNote),
                ["image"] = () => notes.Add(PicNote), ["colorimage"] = () => notes.Add(PicNote),
            };
            if (dialect == "ai")
            {
                Action v = () => { var a = Need(4); if (a != null && cp != null) CurveTo(cp.Value.X, cp.Value.Y, a[0], a[1], a[2], a[3]); };
                Action yy = () => { var a = Need(4); if (a != null) CurveTo(a[0], a[1], a[2], a[3], a[2], a[3]); };
                table["m"] = table["moveto"]; table["l"] = table["lineto"]; table["L"] = table["lineto"];
                table["c"] = table["curveto"]; table["C"] = table["curveto"];
                table["v"] = v; table["V"] = v; table["y"] = yy; table["Y"] = yy;
                table["h"] = CloseSub; table["H"] = CloseSub;
                table["f"] = () => Paint(true); table["F"] = () => Paint(true); table["s"] = () => Paint(true); table["S"] = () => Paint(false);
                table["b"] = () => Paint(true); table["B"] = () => Paint(true); table["n"] = Discard; table["N"] = Discard;
                table["q"] = table["gsave"]; table["Q"] = table["grestore"];
                table["To"] = () => notes.Add(TextNote); table["XI"] = () => notes.Add(PicNote);
            }
            else if (dialect == "casmate")
            {
                table["m"] = table["moveto"]; table["L"] = table["lineto"]; table["c"] = table["curveto"]; table["r"] = table["rlineto"];
                table["f"] = () => Paint(true); table["S"] = () => Paint(false); table["s"] = () => Paint(true);
            }

            // tokenizer: skips comments, strings, hex strings, procedures and the prolog/setup resources
            int len = txt.Length, i = 0, braces = 0;
            Regex skipUntil = null;
            string lastStr = "";
            int LineEnd(int j) { while (j < len && txt[j] != '\n' && txt[j] != '\r') j++; return j; }
            while (i < len)
            {
                char ch = txt[i];
                if (ch == '%')
                {
                    int e = LineEnd(i);
                    var line = txt.Substring(i, e - i);
                    if (skipUntil != null) { if (skipUntil.IsMatch(line)) skipUntil = null; }
                    else if (BeginRes.IsMatch(line)) skipUntil = EndRes;
                    else if (BeginSetup.IsMatch(line)) skipUntil = EndSetup;     // Illustrator keeps brush/pattern art here
                    else if (BeginNP.IsMatch(line)) skipUntil = EndNP;
                    else
                    {
                        var bd = BeginData.Match(line);
                        if (bd.Success)
                        {
                            // raw image data: skip by size
                            int j = e;
                            if (j < len && txt[j] == '\r') j++;
                            if (j < len && txt[j] == '\n') j++;
                            i = (int)Math.Min(len, j + long.Parse(bd.Groups[1].Value, CultureInfo.InvariantCulture));
                            continue;
                        }
                        if (line.StartsWith("%AI5_BeginLayer", StringComparison.Ordinal)) layer = "EPS";
                    }
                    i = e;
                    continue;
                }
                if (skipUntil != null) { i = LineEnd(i) + 1; continue; }
                if (ch == '(')
                {
                    int d = 0, s0 = i;
                    for (; i < len; i++)
                    {
                        char c = txt[i];
                        if (c == '\\') { i++; continue; }
                        if (c == '(') d++;
                        else if (c == ')' && --d == 0) { i++; break; }
                    }
                    lastStr = i - 1 > s0 + 1 ? txt.Substring(s0 + 1, Math.Min(len, i - 1) - s0 - 1) : "";
                    continue;
                }
                if (ch == '/') { i++; while (i < len && !IsDelim(txt[i])) i++; ops.Clear(); continue; }
                if (ch == '<') { int e = txt.IndexOf('>', i); i = e < 0 ? len : e + 1; ops.Clear(); continue; }
                if (ch == '{') { braces++; i++; continue; }
                if (ch == '}') { braces = Math.Max(0, braces - 1); i++; ops.Clear(); continue; }
                if (ch == '[' || ch == ']') { i++; continue; }
                if (char.IsWhiteSpace(ch)) { i++; continue; }
                int k = i;
                while (k < len && !IsDelim(txt[k])) k++;
                if (k == i) k = i + 1;
                var tok = txt.Substring(i, k - i);
                i = k;
                if (braces > 0) continue;
                char f0 = tok[0];
                if ((f0 == '-' || f0 == '+' || f0 == '.' || char.IsDigit(f0))
                    && double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out var num)) { ops.Add(num); continue; }
                if (tok == "Ln" && dialect == "ai") { layer = lastStr.Length > 0 ? lastStr : layer; ops.Clear(); continue; }   // Illustrator layer: (name) Ln
                if (table.TryGetValue(tok, out var act)) act();
                ops.Clear();
            }
            if (cur != null && cur.Segs.Count > 0) subs.Add(cur);
            if (subs.Count > 0) shapes.Add(new SignShape(layer, subs.ToArray()));
            return shapes;
        }
    }
}
