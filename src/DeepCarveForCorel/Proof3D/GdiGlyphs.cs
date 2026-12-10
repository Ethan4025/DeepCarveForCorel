using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using El = DeepCarve.Corel.Proof3D.FaceVectorPure.El;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// A font's glyph outlines asked of Windows by the font's name (GDI GetGlyphOutline), with no font file opened by
    /// DeepCarve. Owner, 2026-12-09 ("I went from MLC Roman Bold SS to MLC Broad Double Outline CR Outlined" and its face
    /// went flat): the last way the 3D view finds a text's letters when no font file in Windows' own font folders could be
    /// matched to the name CorelDRAW gives. Only for a font installed in Windows (FaceVector checks
    /// LetteringFonts.InstalledInWindows first), and only when Windows' answer is that font (<see cref="Describe"/>: it
    /// quietly gives Arial for a name it does not know). Also says which font Windows gives for a name cut to 31 characters
    /// (LetteringFonts.WindowsFace). The outline parsing is pure (<see cref="Parse"/>, FaceVectorSelfTest with Arial).
    /// Each call makes its own memory DC and font and frees them in finally.
    /// </summary>
    internal static class GdiGlyphs
    {
        /// <summary>What Windows says a font is: its names, its em square (design units) and its height (ascent + descent).</summary>
        internal sealed class Info
        {
            public string Family, Face, Style, Full;
            public int Em, Ascent, Descent;
        }

        private const uint GDI_ERROR = 0xFFFFFFFF;
        private const uint GGO_METRICS = 0, GGO_NATIVE = 2, GGO_GLYPH_INDEX = 0x80, GGO_UNHINTED = 0x100, GGI_MARK_NONEXISTING_GLYPHS = 1;
        private const int TT_POLYGON_TYPE = 24, TT_PRIM_LINE = 1, TT_PRIM_QSPLINE = 2, TT_PRIM_CSPLINE = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct GLYPHMETRICS { public uint gmBlackBoxX, gmBlackBoxY; public int gmptGlyphOriginX, gmptGlyphOriginY; public short gmCellIncX, gmCellIncY; }
        [StructLayout(LayoutKind.Sequential)]
        private struct FIXED { public ushort fract; public short value; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MAT2 { public FIXED eM11, eM12, eM21, eM22; }

        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut,
            uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern uint GetOutlineTextMetricsW(IntPtr hdc, uint cb, IntPtr buf);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern uint GetGlyphIndicesW(IntPtr hdc, string text, int count, [Out] ushort[] indices, uint flags);
        [DllImport("gdi32.dll")] private static extern uint GetGlyphOutlineW(IntPtr hdc, uint ch, uint format, out GLYPHMETRICS gm, uint cb, IntPtr buf, ref MAT2 mat);

        // a memory DC with the font selected, freed in finally whatever work does
        private static T With<T>(string name, bool bold, bool italic, int height, Func<IntPtr, T> work)
        {
            IntPtr dc = IntPtr.Zero, font = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) return default(T);
                // DEFAULT_CHARSET 1, OUT_TT_ONLY_PRECIS 7: an outline font only
                font = CreateFontW(-Math.Abs(height), 0, 0, 0, bold ? 700 : 400, italic ? 1u : 0u, 0, 0, 1, 7, 0, 0, 0, name);
                if (font == IntPtr.Zero) return default(T);
                old = SelectObject(dc, font);
                return work(dc);
            }
            finally
            {
                if (dc != IntPtr.Zero && old != IntPtr.Zero) { try { SelectObject(dc, old); } catch { } }
                if (font != IntPtr.Zero) { try { DeleteObject(font); } catch { } }
                if (dc != IntPtr.Zero) { try { DeleteDC(dc); } catch { } }
            }
        }

        // OUTLINETEXTMETRICW (x64 and x86 alike up to otmpFamilyName at 200; the four name "pointers" are offsets into the buffer)
        private static Info ReadMetrics(IntPtr dc)
        {
            uint size = GetOutlineTextMetricsW(dc, 0, IntPtr.Zero);
            if (size == 0 || size > 1 << 20) return null;
            var buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (GetOutlineTextMetricsW(dc, size, buf) == 0) return null;
                string Str(int at)
                {
                    long off = IntPtr.Size == 8 ? Marshal.ReadInt64(buf, at) : Marshal.ReadInt32(buf, at);
                    if (off <= 0 || off >= size) return null;
                    try { return Marshal.PtrToStringUni(IntPtr.Add(buf, (int)off)); } catch { return null; }
                }
                int p = IntPtr.Size;
                return new Info
                {
                    Ascent = Marshal.ReadInt32(buf, 4 + 4), Descent = Marshal.ReadInt32(buf, 4 + 8),
                    Em = Marshal.ReadInt32(buf, 96),
                    Family = Str(200), Face = Str(200 + p), Style = Str(200 + 2 * p), Full = Str(200 + 3 * p)
                };
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        /// <summary>What Windows gives for a font name (its names, em square and height), or null when it gives nothing or not
        /// an outline font. The caller checks the names (LetteringFonts.SameFont): Windows gives another font for an unknown
        /// name. Its ascent and descent are in design units.</summary>
        internal static Info Describe(string name, bool bold, bool italic)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var first = With(name.Trim(), bold, italic, 2048, ReadMetrics);
            if (first == null || first.Em <= 0 || first.Em > 32768) return null;
            if (first.Em == 2048) return first;
            // the height in design units: made again at the em square's own size
            return With(name.Trim(), bold, italic, first.Em, ReadMetrics) ?? first;
        }

        /// <summary>
        /// The font's glyphs as the 3D view's letters (FaceText.Font), read from Windows one character at a time (cached), at
        /// an em of 1, y up, the pen at 0, 0 on the baseline. Null when Windows does not give this font (Describe, SameFont).
        /// </summary>
        internal static FaceText.Font Font(string name, bool bold, bool italic, out Info info)
        {
            info = Describe(name, bold, italic);
            if (info == null) return null;
            var nm = name.Trim();
            int em = info.Em;
            var cache = new Dictionary<char, FaceText.Glyph>();
            var gate = new object();
            FaceText.Glyph Of(char ch)
            {
                lock (gate) { if (cache.TryGetValue(ch, out var known)) return known; }
                FaceText.Glyph g = null;
                try { g = With(nm, bold, italic, em, dc => ReadGlyph(dc, ch, em)); } catch { g = null; }
                lock (gate) { if (cache.Count > 2000) cache.Clear(); cache[ch] = g; }
                return g;
            }
            var space = Of(' ');
            return new FaceText.Font
            {
                GlyphOf = Of,
                Space = space != null && space.Advance > 0 ? space.Advance : 0.25,
                Height = em > 0 && info.Ascent + info.Descent > 0 ? (double)(info.Ascent + info.Descent) / em : 1.2,
                Name = nm + " (from Windows)"
            };
        }

        // one glyph at the em square's size, unhinted (design units), scaled to an em of 1
        private static FaceText.Glyph ReadGlyph(IntPtr dc, char ch, int em)
        {
            var idx = new ushort[1];
            if (GetGlyphIndicesW(dc, ch.ToString(), 1, idx, GGI_MARK_NONEXISTING_GLYPHS) == GDI_ERROR || idx[0] == 0xFFFF) return null;
            var mat = new MAT2 { eM11 = new FIXED { value = 1 }, eM22 = new FIXED { value = 1 } };
            uint fmt = GGO_GLYPH_INDEX | GGO_UNHINTED;
            if (GetGlyphOutlineW(dc, idx[0], fmt | GGO_METRICS, out var gm, 0, IntPtr.Zero, ref mat) == GDI_ERROR) return null;
            var g = new FaceText.Glyph { Advance = (double)gm.gmCellIncX / em };
            uint size = GetGlyphOutlineW(dc, idx[0], fmt | GGO_NATIVE, out gm, 0, IntPtr.Zero, ref mat);
            if (size == GDI_ERROR) return null;
            if (size == 0) return g;   // a space: an advance, no outline
            var buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (GetGlyphOutlineW(dc, idx[0], fmt | GGO_NATIVE, out gm, size, buf, ref mat) == GDI_ERROR) return null;
                var bytes = new byte[size];
                Marshal.Copy(buf, bytes, 0, (int)size);
                g.Path.AddRange(Parse(bytes, bytes.Length, em));
                return g;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        private static double Fx(byte[] b, int at) => BitConverter.ToInt16(b, at + 2) + BitConverter.ToUInt16(b, at) / 65536.0;

        /// <summary>
        /// A GGO_NATIVE outline buffer (TTPOLYGONHEADER { cb, dwType 24, pfxStart } then TTPOLYCURVE { wType, cpfx, apfx[] }
        /// records) as path points at an em of 1, y up (pure): lines; quadratic splines (TT_PRIM_QSPLINE: each control point
        /// ends at the middle of it and the next, the last at the last point) as cubics; cubic splines (TT_PRIM_CSPLINE) in
        /// threes. Every contour is closed. A broken buffer gives what was read up to the break.
        /// </summary>
        internal static List<El> Parse(byte[] buf, int len, double em)
        {
            var o = new List<El>();
            if (buf == null || !(em > 0)) return o;
            len = Math.Min(len, buf.Length);
            int at = 0;
            while (at + 16 <= len)
            {
                int cb = BitConverter.ToInt32(buf, at), type = BitConverter.ToInt32(buf, at + 4);
                if (cb < 16 || at + cb > len || type != TT_POLYGON_TYPE) break;
                double cx = Fx(buf, at + 8) / em, cy = Fx(buf, at + 12) / em;
                var contour = new List<El> { new El(cx, cy, FaceVectorPure.Start, true) };
                int p = at + 16, end = at + cb;
                while (p + 4 <= end)
                {
                    int wType = BitConverter.ToUInt16(buf, p), n = BitConverter.ToUInt16(buf, p + 2);
                    if (n == 0 || p + 4 + n * 8 > end) { p = end; break; }
                    var pts = new (double X, double Y)[n];
                    for (int i = 0; i < n; i++) pts[i] = (Fx(buf, p + 4 + i * 8) / em, Fx(buf, p + 8 + i * 8) / em);
                    if (wType == TT_PRIM_LINE)
                        foreach (var q in pts) { contour.Add(new El(q.X, q.Y, FaceVectorPure.Line, true)); cx = q.X; cy = q.Y; }
                    else if (wType == TT_PRIM_QSPLINE)
                    {
                        for (int i = 0; i < n - 1; i++)
                        {
                            var c = pts[i];
                            var e = i < n - 2 ? ((pts[i].X + pts[i + 1].X) / 2, (pts[i].Y + pts[i + 1].Y) / 2) : pts[n - 1];
                            contour.Add(new El(cx + 2.0 / 3 * (c.X - cx), cy + 2.0 / 3 * (c.Y - cy), FaceVectorPure.Control, true));
                            contour.Add(new El(e.Item1 + 2.0 / 3 * (c.X - e.Item1), e.Item2 + 2.0 / 3 * (c.Y - e.Item2), FaceVectorPure.Control, true));
                            contour.Add(new El(e.Item1, e.Item2, FaceVectorPure.Curve, true));
                            cx = e.Item1; cy = e.Item2;
                        }
                    }
                    else if (wType == TT_PRIM_CSPLINE)
                    {
                        for (int i = 0; i + 2 < n; i += 3)
                        {
                            contour.Add(new El(pts[i].X, pts[i].Y, FaceVectorPure.Control, true));
                            contour.Add(new El(pts[i + 1].X, pts[i + 1].Y, FaceVectorPure.Control, true));
                            contour.Add(new El(pts[i + 2].X, pts[i + 2].Y, FaceVectorPure.Curve, true));
                            cx = pts[i + 2].X; cy = pts[i + 2].Y;
                        }
                    }
                    p += 4 + n * 8;
                }
                if (contour.Count > 1) o.AddRange(contour);
                at += cb;
            }
            return o;
        }
    }
}
