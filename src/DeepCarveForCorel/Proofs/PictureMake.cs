using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Proofs
{
    /// <summary>
    /// Ceramic and etching files made from the CorelDRAW selection (owner, 2026-12-08, docs\OwnerAnswers-2026-12-07.md
    /// answer 2), for the order open in the DeepCarve Orders docker:
    ///   Make ceramic files  the selected photo in its shape (a PowerClip, or a cropped picture) as a PDF of just the
    ///                       selection: the print file (Production Ceramic), and a light PNG of it: the proof (Ceramic Design).
    ///   Make etching BMP    the selection as a black-and-white 1-bit BMP: the design copy (the Etching proof). CorelDRAW
    ///                       draws the selection in grays at the chosen resolution (default 300 dpi); the grays are then
    ///                       made black or white with error diffusion (Floyd-Steinberg), so photo shading shows as dots.
    ///                       This is the picture for the Etching proof slot (owner, 2026-12-09, answer 1 "b"); a PhotoGrave
    ///                       proof can still be added there by hand (+ Add picture: Etching, Proof).
    /// Both work on the selection only and do not change the drawing: nothing is drawn, moved or selected, so there is no
    /// undo step; the PDF settings changed for the export are put back and the drawing's "changed" mark is kept as it was.
    /// The files are written to a temp folder (PictureService.NewPasteFolder) and then saved like any picture (numbered
    /// names, never replacing a file) and uploaded (PictureActions.SaveMadeAsync). None of it counts as design time.
    /// The etching BMP is made in two parts: CorelDRAW writes the gray picture (EtchingGray, on CorelDRAW's thread, autosave
    /// held), then the dots and the BMP are made off CorelDRAW's thread (EtchingFinish), a band of rows at a time with two
    /// rows of error, so a large etching does not hold CorelDRAW or need the whole picture several times in memory
    /// (review fix, 2026-12-08).
    /// </summary>
    public static class PictureMake
    {
        public const int EtchDpiDefault = 300, EtchDpiMin = 100, EtchDpiMax = 1200;
        /// <summary>The long side of the etching BMP is kept to this many pixels (a lower resolution is used and said).
        /// 8000, not 12000 (review fix 2026-12-08): about 26 in at 300 dpi; keeps the gray picture CorelDRAW writes and the
        /// add-on reads back to at most 64 MB.</summary>
        public const int EtchMaxPixels = 8000;
        /// <summary>The ceramic print PDF: a picture finer than this is brought down to it (a coarser one is left as it is).</summary>
        public const int CeramicPdfDpi = 300;
        /// <summary>The light PNG proof: at most this resolution and this long side.</summary>
        public const int CeramicPngDpi = 150, CeramicPngMaxPixels = 1600;

        // ---- Make ceramic files ------------------------------------------------------------------------

        /// <summary>Writes the ceramic print PDF and the light PNG of the selection; <paramref name="note"/> says anything the
        /// user should know (no shape mask found).</summary>
        public static List<MadePicture> Ceramic(Application app, out string note)
        {
            note = null;
            var doc = ActiveDoc(app);
            var sel = Selection(doc, "Select the photo in its shape (the PowerClip) on the page, then press Make ceramic files again.");
            int clipped = 0, bitmaps = 0;
            foreach (Shape s in sel) Count(s, false, ref clipped, ref bitmaps, 0);
            if (clipped == 0 && bitmaps == 0)
                throw new InvalidOperationException("There is no photo in what is selected. Put the photo inside its shape (Object > PowerClip > Place inside frame), select the shape, then press Make ceramic files again.");
            if (clipped == 0)
                note = "No shape holding the photo (PowerClip) was found, so the picture's own edges were used. If the photo should be masked by a shape, place it inside the shape and make the files again.";

            var dir = PictureService.NewPasteFolder();
            var pdf = Path.Combine(dir, "Ceramic print.pdf");
            var png = Path.Combine(dir, "Ceramic proof.png");
            using (Orders.OrderTimer.NotTimed())
            {
                bool dirty = true;
                try { dirty = doc.Dirty; } catch { }
                try
                {
                    double w = app.ConvertUnits(sel.SizeWidth, doc.Unit, cdrUnit.cdrInch);
                    double h = app.ConvertUnits(sel.SizeHeight, doc.Unit, cdrUnit.cdrInch);
                    SelectionPdf(doc, pdf);
                    var f = doc.ExportBitmap(png, cdrFilter.cdrPNG, cdrExportRange.cdrSelection, cdrImageType.cdrRGBColorImage,
                        0, 0, DpiFor(w, h, CeramicPngDpi, CeramicPngMaxPixels), DpiFor(w, h, CeramicPngDpi, CeramicPngMaxPixels),
                        cdrAntiAliasingType.cdrNormalAntiAliasing, false, true, true, false, cdrCompressionType.cdrCompressionNone, null, null);
                    f.Finish();
                    Written(pdf, "the print PDF"); Written(png, "the proof PNG");
                }
                catch
                {
                    PictureService.ForgetPasted(pdf);       // the temp folder and what is in it
                    throw;
                }
                finally
                {
                    try { if (!dirty) doc.Dirty = false; } catch { }
                }
            }
            Log.Write("pictures: ceramic files made from the selection (" + sel.Count + " shape(s), " + clipped + " masked)");
            return new List<MadePicture>
            {
                new MadePicture(PictureSlots.Ceramic, PictureSlots.Production, pdf),
                new MadePicture(PictureSlots.Ceramic, PictureSlots.Proof, png)
            };
        }

        /// <summary>A PDF of the selection only: text as curves, pictures at most 300 dpi; the drawing's own PDF
        /// settings are put back afterwards.</summary>
        private static void SelectionPdf(Document doc, string file)
        {
            var st = doc.PDFSettings;
            var range = st.PublishRange; var curves = st.TextAsCurves;
            bool dsColor = st.DownsampleColor, dsGray = st.DownsampleGray;
            int resColor = st.ColorResolution, resGray = st.GrayResolution;
            try
            {
                st.PublishRange = pdfExportRange.pdfSelection;
                st.TextAsCurves = true;
                // a photo finer than 300 dpi is brought down to 300 dpi (enough for the print) so the file stays small
                st.DownsampleColor = true; st.ColorResolution = CeramicPdfDpi;
                st.DownsampleGray = true; st.GrayResolution = CeramicPdfDpi;
                doc.PublishToPDF(file);
            }
            finally
            {
                try { st.PublishRange = range; } catch { }
                try { st.TextAsCurves = curves; } catch { }
                try { st.DownsampleColor = dsColor; } catch { }      // each in its own try: one failing does not keep
                try { st.ColorResolution = resColor; } catch { }     // the others from being put back (review fix)
                try { st.DownsampleGray = dsGray; } catch { }
                try { st.GrayResolution = resGray; } catch { }
            }
        }

        // counts the pictures in the selection: inside a PowerClip (masked by a shape) or on their own
        private static void Count(Shape s, bool inClip, ref int clipped, ref int bitmaps, int depth)
        {
            if (depth > 20) return;
            cdrShapeType t;
            try { t = s.Type; } catch { return; }
            if (t == cdrShapeType.cdrBitmapShape) { if (inClip) clipped++; else bitmaps++; }
            if (t == cdrShapeType.cdrGroupShape)
                try { foreach (Shape c in s.Shapes) Count(c, inClip, ref clipped, ref bitmaps, depth + 1); } catch { }
            PowerClip pc = null;
            try { pc = s.PowerClip; } catch { }
            if (pc != null)
                try { foreach (Shape c in pc.Shapes) Count(c, true, ref clipped, ref bitmaps, depth + 1); } catch { }
            // the picture itself selected inside its PowerClip (while editing the PowerClip's contents)
            if (!inClip && t == cdrShapeType.cdrBitmapShape)
                try { if (s.PowerClipParent != null) { bitmaps--; clipped++; } } catch { }
        }

        // ---- Make etching BMP -------------------------------------------------------------------------

        /// <summary>The gray picture of the selection CorelDRAW wrote, waiting to become the 1-bit BMP (EtchingFinish).</summary>
        public sealed class EtchingGrayFile
        {
            public string Gray, Bmp;
            public int Dpi;
        }

        /// <summary>Part one, on CorelDRAW's thread: CorelDRAW writes the selection in grays at <paramref name="dpi"/> (or
        /// lower for a very large selection: the answer's Dpi says the one used). Nothing in the drawing changes.</summary>
        public static EtchingGrayFile EtchingGray(Application app, int? dpi)
        {
            var doc = ActiveDoc(app);
            var sel = Selection(doc, "Select the etching picture on the page, then press Make etching BMP again.");
            double w = app.ConvertUnits(sel.SizeWidth, doc.Unit, cdrUnit.cdrInch);
            double h = app.ConvertUnits(sel.SizeHeight, doc.Unit, cdrUnit.cdrInch);
            int usedDpi = EtchDpi(dpi, w, h);
            var dir = PictureService.NewPasteFolder();
            var gray = Path.Combine(dir, "gray.png");
            var bmp = Path.Combine(dir, "Etching design.bmp");
            using (Orders.OrderTimer.NotTimed())
            {
                bool dirty = true;
                try { dirty = doc.Dirty; } catch { }
                try
                {
                    // white behind the selection (not see-through), so what is not drawn is white in the BMP
                    var f = doc.ExportBitmap(gray, cdrFilter.cdrPNG, cdrExportRange.cdrSelection, cdrImageType.cdrGrayscaleImage,
                        0, 0, usedDpi, usedDpi, cdrAntiAliasingType.cdrNormalAntiAliasing, false, false, true, false,
                        cdrCompressionType.cdrCompressionNone, null, null);
                    f.Finish();
                    Written(gray, "the etching picture");
                }
                catch
                {
                    PictureService.ForgetPasted(bmp);
                    throw;
                }
                finally
                {
                    try { if (!dirty) doc.Dirty = false; } catch { }
                }
            }
            return new EtchingGrayFile { Gray = gray, Bmp = bmp, Dpi = usedDpi };
        }

        /// <summary>Part two, off CorelDRAW's thread (no CorelDRAW in it): the gray picture made black and white and written
        /// as the 1-bit BMP; the gray picture is deleted. On a failure the temp folder is deleted.</summary>
        public static List<MadePicture> EtchingFinish(EtchingGrayFile g)
        {
            try
            {
                byte[] bytes;
                using (var fs = File.OpenRead(g.Gray))
                {
                    var src = BitmapFrame.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                    bytes = DitherToBmp1(new FormatConvertedBitmap(src, PixelFormats.Gray8, null, 0), g.Dpi);
                }
                File.WriteAllBytes(g.Bmp, bytes);
                try { File.Delete(g.Gray); } catch { }
            }
            catch
            {
                PictureService.ForgetPasted(g.Bmp);
                throw;
            }
            Log.Write("pictures: etching BMP made from the selection at " + g.Dpi + " dpi");
            return new List<MadePicture> { new MadePicture(PictureSlots.Etching, PictureSlots.Proof, g.Bmp) };
        }

        /// <summary>The words for the resolution used, said after Make etching BMP.</summary>
        public static string EtchDpiWords(int? asked, int used)
        {
            int wanted = asked == null || asked.Value <= 0 ? EtchDpiDefault : asked.Value;
            int kept = Math.Max(EtchDpiMin, Math.Min(EtchDpiMax, wanted));
            var words = "Black-and-white BMP made at " + used + " dpi";
            if (used < kept)
                return words + ": the selection is large, so the resolution was lowered to keep the BMP at most " + EtchMaxPixels +
                       " pixels on its long side (" + wanted + " dpi was asked for).";
            if (used != wanted)
                return words + " (" + wanted + " dpi was asked for; the BMP is kept between " + EtchDpiMin + " and " + EtchDpiMax + " dpi).";
            return words + ".";
        }

        /// <summary>The resolution used: the one asked for (default 300) kept between 100 and 1200 dpi, and lowered so the
        /// long side is at most <see cref="EtchMaxPixels"/> pixels.</summary>
        public static int EtchDpi(int? asked, double widthIn, double heightIn)
        {
            int dpi = asked ?? EtchDpiDefault;
            if (dpi <= 0) dpi = EtchDpiDefault;
            dpi = Math.Max(EtchDpiMin, Math.Min(EtchDpiMax, dpi));
            double longest = Math.Max(widthIn, heightIn);
            if (longest > 0 && dpi * longest > EtchMaxPixels) dpi = Math.Max(12, (int)Math.Floor(EtchMaxPixels / longest));
            return dpi;
        }

        /// <summary>Grays (0 black .. 255 white, one byte a pixel, rows top first) made black or white by error diffusion
        /// (Floyd-Steinberg). The answer has one byte a pixel: 1 white, 0 black.</summary>
        public static byte[] Dither(byte[] gray, int w, int h)
        {
            var outPx = new byte[w * h];
            var d = new Diffuser(w);
            for (int y = 0; y < h; y++) d.Row(gray, y * w, y + 1 < h, outPx, y * w, false);
            return outPx;
        }

        /// <summary>The same dots as Bmp1(Dither(...)), written straight into the 1-bit BMP: the error is kept for two rows
        /// only, and the grays are read a band of rows at a time.</summary>
        public static byte[] DitherToBmp1(byte[] gray, int w, int h, int dpi)
            => DitherToBmp1(w, h, dpi, (y0, rows, buf) => Buffer.BlockCopy(gray, y0 * w, buf, 0, rows * w));

        private static byte[] DitherToBmp1(BitmapSource g, int dpi)
        {
            int w = g.PixelWidth;
            return DitherToBmp1(w, g.PixelHeight, dpi, (y0, rows, buf) => g.CopyPixels(new System.Windows.Int32Rect(0, y0, w, rows), buf, w, 0));
        }

        private static byte[] DitherToBmp1(int w, int h, int dpi, Action<int, int, byte[]> readRows)
        {
            var b = BmpStart(w, h, dpi, out int row, out int dataOffset);
            int band = Math.Max(1, Math.Min(h, (1 << 22) / w));        // about 4 MB of grays at a time
            var buf = new byte[band * w];
            var d = new Diffuser(w);
            for (int y0 = 0; y0 < h; y0 += band)
            {
                int rows = Math.Min(band, h - y0);
                readRows(y0, rows, buf);
                for (int r = 0; r < rows; r++)
                {
                    int y = y0 + r;
                    d.Row(buf, r * w, y + 1 < h, b, dataOffset + (h - 1 - y) * row, true);
                }
            }
            return b;
        }

        // Floyd-Steinberg error diffusion one row at a time, the error kept in two rows
        private sealed class Diffuser
        {
            private readonly int _w;
            private float[] _cur, _next;
            public Diffuser(int w) { _w = w; _cur = new float[w]; _next = new float[w]; }

            // the row of grays at src[off..off+w): each pixel white (1) or black (0), as bytes at dst[at + x] or, packed, as
            // the bits of a 1-bit BMP row starting at dst[at]
            public void Row(byte[] src, int off, bool more, byte[] dst, int at, bool packed)
            {
                var cur = _cur; var next = _next;
                for (int x = 0; x < _w; x++)
                {
                    float old = cur[x] + src[off + x];
                    bool white = old >= 128f;
                    if (white) { if (packed) dst[at + (x >> 3)] |= (byte)(0x80 >> (x & 7)); else dst[at + x] = 1; }
                    float e = old - (white ? 255f : 0f);
                    if (x + 1 < _w) cur[x + 1] += e * 7f / 16f;
                    if (more)
                    {
                        if (x > 0) next[x - 1] += e * 3f / 16f;
                        next[x] += e * 5f / 16f;
                        if (x + 1 < _w) next[x + 1] += e * 1f / 16f;
                    }
                }
                Array.Clear(cur, 0, _w);
                _cur = next; _next = cur;
            }
        }

        /// <summary>A 1-bit Windows BMP (black and white palette, rows bottom first, each row padded to 4 bytes) of
        /// <paramref name="bits"/> (one byte a pixel: 1 white, 0 black), marked with <paramref name="dpi"/>.</summary>
        public static byte[] Bmp1(byte[] bits, int w, int h, int dpi)
        {
            var b = BmpStart(w, h, dpi, out int row, out int dataOffset);
            for (int y = 0; y < h; y++)
            {
                int dst = dataOffset + (h - 1 - y) * row;
                for (int x = 0; x < w; x++)
                    if (bits[y * w + x] != 0) b[dst + (x >> 3)] |= (byte)(0x80 >> (x & 7));
            }
            return b;
        }

        // the 1-bit BMP with its header and black and white palette written and every pixel black
        private static byte[] BmpStart(int w, int h, int dpi, out int row, out int dataOffset)
        {
            if (w <= 0 || h <= 0) throw new InvalidOperationException("The etching picture is empty.");
            row = ((w + 31) / 32) * 4;
            dataOffset = 14 + 40 + 8;
            long size = dataOffset + (long)row * h;
            if (size > int.MaxValue) throw new InvalidOperationException("The etching picture is too large.");
            int ppm = (int)Math.Round(dpi / 0.0254);
            var b = new byte[size];
            void U16(int at, int v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); }
            void U32(int at, int v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); b[at + 2] = (byte)(v >> 16); b[at + 3] = (byte)(v >> 24); }
            b[0] = (byte)'B'; b[1] = (byte)'M'; U32(2, (int)size); U32(10, dataOffset);
            U32(14, 40); U32(18, w); U32(22, h); U16(26, 1); U16(28, 1); U32(30, 0); U32(34, row * h);
            U32(38, ppm); U32(42, ppm); U32(46, 2); U32(50, 2);
            // palette: 0 black, 1 white (blue, green, red, 0)
            b[54] = 0; b[55] = 0; b[56] = 0; b[57] = 0;
            b[58] = 255; b[59] = 255; b[60] = 255; b[61] = 0;
            return b;
        }

        // ---- shared ------------------------------------------------------------------------------------

        private static Document ActiveDoc(Application app)
        {
            if (app == null) throw new InvalidOperationException("CorelDRAW is not available to the DeepCarve Orders docker.");
            return app.ActiveDocument ?? throw new InvalidOperationException("Open the drawing in CorelDRAW first.");
        }

        private static ShapeRange Selection(Document doc, string none)
        {
            var sel = doc.SelectionRange;
            if (sel == null || sel.Count == 0) throw new InvalidOperationException("Nothing is selected. " + none);
            return sel;
        }

        private static void Written(string file, string what)
        {
            if (!File.Exists(file) || new FileInfo(file).Length == 0)
                throw new InvalidOperationException("CorelDRAW did not write " + what + ". Try again; if it keeps failing, check that the selection shows on the page.");
        }

        private static int DpiFor(double widthIn, double heightIn, int wanted, int maxPixels)
        {
            double longest = Math.Max(widthIn, heightIn);
            if (longest <= 0) return wanted;
            return (int)Math.Max(12, Math.Min(wanted, Math.Floor(maxPixels / longest)));
        }
    }
}
