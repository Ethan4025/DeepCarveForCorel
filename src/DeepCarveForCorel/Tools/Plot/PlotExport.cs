using System;
using System.Diagnostics;
using System.IO;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Files and prints made from the drawing: PDF, Illustrator, plotter (PLT), pictures, quick print, and the
    /// size-and-area note. NONE of them changes the drawing: work that needs changed shapes (text as curves,
    /// scaling, a bigger page) is done in a temporary document made from a copy, which is closed afterwards.
    /// Everything is written under the Exports folder (Documents\DeepCarve\Exports unless changed in Settings),
    /// in a folder per kind, with numbered names (never overwritten). The PDF choices are in
    /// Settings > Plot (there is no separate PDF settings window).
    /// </summary>
    internal static class PlotExport
    {
        private const int PictureQuality = 90;     // JPEG quality of pictures, 1..100
        private const int PrintDpi = 300;

        /// <summary>Setting: resolution of black-and-white pictures in PDFs (colour and gray use "plot.pdf-dpi").</summary>
        internal const string MonoDpiKey = "plot.pdf-mono-dpi";
        /// <summary>Flag (off): artwork bigger than the page is scaled down onto the page instead of the PDF page growing.</summary>
        internal const string ShrinkKey = "plot.pdf-shrink";
        /// <summary>Flag (on): with nothing selected, ask before exporting the whole page.</summary>
        internal const string AskEmptyKey = "plot.pdf-ask-empty";
        /// <summary>Flag (on): text as curves in PDFs.</summary>
        internal const string CurvesKey = "plot.pdf-text-curves";

        /// <summary>&lt;Exports folder&gt;\&lt;kind&gt;, created.</summary>
        public static string Folder(string kind) => ToolPaths.Own(Path.Combine("Exports", kind));

        /// <summary>Opens a folder in Windows Explorer.</summary>
        public static void Open(string folder)
        {
            try { Process.Start("explorer.exe", "\"" + folder + "\""); }
            catch (Exception ex) { Log.Write("tools: folder not opened: " + ex.Message); throw new ToolStop("The folder could not be opened: " + folder); }
        }

        // the note after an export: where it went, with a button that shows the file
        private static void Done(string title, string file, string extra = null)
        {
            Log.Write("tools: exported " + Path.GetFileName(file));
            var msg = "Saved " + Path.GetFileName(file) + " in " + Path.GetDirectoryName(file) + "." + (extra == null ? "" : "\n\n" + extra);
            if (ToolDialogs.Confirm(title, msg, "Show file", "Close"))
            {
                try { Process.Start("explorer.exe", "/select,\"" + file + "\""); } catch (Exception ex) { Log.Write("tools: file not shown: " + ex.Message); }
            }
        }

        // ------------------------------------------------------------------ PDF

        /// <summary>
        /// A PDF named after the drawing: of the selection when something is selected, else of the current page
        /// (after asking, when that setting is on). The drawing is NEVER changed: when the artwork is bigger than
        /// the page, a temporary copy is exported instead, either on a page that fits it (plus the margin) or,
        /// with "Shrink to page" on, scaled down onto a page the size of the drawing's page.
        /// </summary>
        public static void Pdf()
        {
            const string title = "Export a PDF";
            var doc = ToolKit.Doc;
            var sel = ToolKit.Selection(0);
            bool useSel = sel != null && sel.Count > 0;
            if (!useSel && ToolSettings.Flag(AskEmptyKey, true)
                && !ToolDialogs.Confirm(title, "Nothing is selected. Export the whole page?", "Export the page", "Cancel")) return;

            double pageW = 0, pageH = 0, offX = 0, offY = 0;
            bool bigger = ToolKit.Look(d =>
            {
                var page = d.ActivePage;
                if (!useSel && page.Shapes.Count == 0) throw new ToolStop("This page is empty: there is nothing to export.");
                double l, b, rt, t;
                if (useSel) { var box = PlotBox.Of(sel); l = box.X; b = box.Y; rt = box.Right; t = box.Top; offX = box.CX - page.CenterX; offY = box.CY - page.CenterY; }
                else { var r = page.GetObjectsBoundingBox(false, false); l = r.Left; b = r.Bottom; rt = r.Right; t = r.Top; }
                pageW = page.SizeWidth; pageH = page.SizeHeight;
                const double tol = 0.001;
                return l < page.LeftX - tol || rt > page.RightX + tol || b < page.BottomY - tol || t > page.TopY + tol;
            });
            var file = ToolPaths.Free(Folder("PDF"), ToolPaths.DocName(doc), ".pdf");
            double margin = ToolSettings.Number("plot.pdf-margin");

            if (!bigger && !useSel)
            {
                Publish(doc, file);
                Done(title, file);
                return;
            }
            if (!bigger)
            {
                // only the selection, where it sits on a page the size of the drawing's
                ToolKit.Look(d => { OnCopy(d, sel, tmp => { PlaceOnPage(tmp, pageW, pageH, offX, offY); Publish(tmp, file); }); return 0; });
                Done(title, file, "Only the selection is in this PDF.");
                return;
            }
            if (ToolSettings.Flag(ShrinkKey, false))
            {
                double scale = 1;
                ToolKit.Look(d => { OnCopy(d, useSel ? sel : d.ActivePage.Shapes.All(), tmp => { scale = ShrinkToPage(tmp, pageW, pageH, margin); Publish(tmp, file); }); return 0; });
                Done(title, file, "The artwork is bigger than the page, so the PDF shows it at " + Math.Round(scale * 100) + " % to fit the page. Your drawing was not changed.");
                return;
            }
            ToolKit.Look(d => { OnCopy(d, useSel ? sel : d.ActivePage.Shapes.All(), tmp => { FitPage(tmp, margin); Publish(tmp, file); }); return 0; });
            Done(title, file, "The artwork is bigger than the page, so the PDF page is bigger, with a " + ToolDialogs.Num(margin) + " in margin. Your drawing's page was not changed.");
        }

        // the temporary page the size of the drawing's, with the artwork where it was relative to the page centre
        private static void PlaceOnPage(Document tmp, double w, double h, double offX, double offY)
        {
            var page = tmp.ActivePage;
            page.SetSize(Math.Max(0.1, w), Math.Max(0.1, h));
            var all = page.Shapes.All();
            var b = PlotBox.Of(all);   // SetSize shifts the shapes' coordinates: measure after it
            all.Move(page.CenterX + offX - b.CX, page.CenterY + offY - b.CY);
        }

        // the temporary page the size of the drawing's, the artwork scaled down to fit inside the margin and centred; returns the scale
        private static double ShrinkToPage(Document tmp, double w, double h, double margin)
        {
            var page = tmp.ActivePage;
            page.SetSize(Math.Max(0.1, w), Math.Max(0.1, h));
            var all = page.Shapes.All();
            var b = PlotBox.Of(all);
            if (b.W <= 0.001 || b.H <= 0.001) throw new ToolStop("The artwork has no size to export.");
            double m = Math.Min(margin, Math.Min(w, h) / 4);
            double k = Math.Min(1, Math.Min((w - 2 * m) / b.W, (h - 2 * m) / b.H));
            if (k <= 0) k = Math.Min(w / b.W, h / b.H);
            if (k < 1) all.Stretch(k, k, true);
            b = PlotBox.Of(all);
            all.Move(page.CenterX - b.CX, page.CenterY - b.CY);
            return k;
        }

        // publishes the active page with our settings, putting the document's own PDF settings back afterwards
        private static void Publish(Document doc, string file)
        {
            var s = doc.PDFSettings;
            var range = s.PublishRange; var curves = s.TextAsCurves; var color = s.ColorResolution; var gray = s.GrayResolution;
            var jpeg = s.JPEGQualityFactor; var comp = s.BitmapCompression;
            int mono = 0; bool dc = false, dg = false, dm = false, extra = false;
            try { mono = s.MonoResolution; dc = s.DownsampleColor; dg = s.DownsampleGray; dm = s.DownsampleMono; extra = true; } catch { }
            try
            {
                int dpi = (int)Math.Round(ToolSettings.Number("plot.pdf-dpi", 200));
                int monoDpi = (int)Math.Round(ToolSettings.Number(MonoDpiKey, 600));
                s.PublishRange = pdfExportRange.pdfCurrentPage;
                s.TextAsCurves = ToolSettings.Flag(CurvesKey, true);
                s.ColorResolution = dpi;
                s.GrayResolution = dpi;
                try
                {
                    s.MonoResolution = monoDpi;
                    s.DownsampleColor = true; s.DownsampleGray = true; s.DownsampleMono = true;
                }
                catch (Exception ex) { Log.Write("tools: PDF black-and-white resolution not set: " + ex.Message); }
                s.BitmapCompression = pdfBitmapCompressionType.pdfJPEG;
                s.JPEGQualityFactor = JpegFactor(ToolSettings.Number("plot.pdf-jpeg-quality", 90));
                s.PublishToPDF(file);
            }
            finally
            {
                try { s.PublishRange = range; s.TextAsCurves = curves; s.ColorResolution = color; s.GrayResolution = gray; s.JPEGQualityFactor = jpeg; s.BitmapCompression = comp; }
                catch (Exception ex) { Log.Write("tools: PDF settings not put back: " + ex.Message); }
                if (extra)
                {
                    try { s.MonoResolution = mono; s.DownsampleColor = dc; s.DownsampleGray = dg; s.DownsampleMono = dm; }
                    catch (Exception ex) { Log.Write("tools: PDF settings not put back: " + ex.Message); }
                }
            }
            if (!File.Exists(file)) throw new ToolStop("CorelDRAW did not write the PDF. Try File > Export instead.");
        }

        // CorelDRAW's PDF JPEG factor runs from 2 (best) to 255 (smallest); ours is a quality 10..100 (26 ≈ 90 %)
        private static int JpegFactor(double quality)
        {
            var q = Math.Max(1, Math.Min(100, quality));
            return (int)Math.Max(2, Math.Min(255, Math.Round(2 + (100 - q) / 99.0 * 253)));
        }

        // ------------------------------------------------------------------ AI and PLT

        /// <summary>
        /// The selection as an Illustrator file with text as curves (on a temporary copy). Pictures and granite fills
        /// are offered as a grayscale copy instead of the export being refused.
        /// </summary>
        public static void Ai()
        {
            var sel = ToolKit.Selection(1, "Select the artwork to export first.");
            bool pictures = false, granite = false;
            foreach (var s in PlotDraw.Deep(sel))
            {
                if (PlotDraw.IsPicture(s)) pictures = true;
                else if (PlotDraw.HasGranite(s)) granite = true;
            }
            bool gray = false;
            if (pictures || granite)
            {
                var what = pictures && granite ? "photos and granite fills" : pictures ? "photos" : "granite fills";
                if (ToolDialogs.Choose("Export for Illustrator", "The selection has " + what + ", which do not carry over well to Illustrator. Export a grayscale copy instead? " +
                                       "Granite becomes plain gray and photos are left out. Your drawing is not changed.", "Export grayscale copy") != 0) return;
                gray = true;
            }
            var doc = ToolKit.Doc;
            var file = ToolPaths.Free(Folder("AI"), ToolPaths.DocName(doc), ".ai");
            ToolKit.Look(d => { OnCopy(d, sel, tmp => { DropNonArt(tmp); if (gray) Grayscale(tmp); TextToCurves(tmp); ExportAll(tmp, file, cdrFilter.cdrAI); }); return 0; });
            Done("Export for Illustrator", file, gray ? "This is a grayscale copy: granite is plain gray and photos are left out." : null);
        }

        /// <summary>The selection as HPGL for a plotter (text as curves, on a temporary copy). The page is not resized.</summary>
        public static void Plt()
        {
            var sel = ToolKit.Selection(1, "Select the artwork to plot first.");
            var doc = ToolKit.Doc;
            var file = ToolPaths.Free(Folder("PLT"), ToolPaths.DocName(doc), ".plt");
            ToolKit.Look(d => { OnCopy(d, sel, tmp => { DropNonArt(tmp); TextToCurves(tmp); ExportAll(tmp, file, cdrFilter.cdrPLT); }); return 0; });
            Done("Export a plotter file", file);
        }

        private static void ExportAll(Document tmp, string file, cdrFilter filter)
        {
            tmp.ActivePage.Shapes.All().CreateSelection();
            var f = tmp.ExportEx(file, filter, cdrExportRange.cdrSelection);
            f.Finish();
            if (!File.Exists(file)) throw new ToolStop("CorelDRAW did not write " + Path.GetFileName(file) + ".");
        }

        // joint lines, the proof info bar and DeepCarve's mark layers never go into a cut file (temporary copy only)
        private static void DropNonArt(Document tmp)
        {
            foreach (var s in PlotDraw.Deep(tmp.ActivePage.Shapes.All()))
            {
                try { if (PlotDraw.AlwaysOff(s)) s.Delete(); }
                catch { }   // a shape that went with a group deleted before it
            }
            if (tmp.ActivePage.Shapes.Count == 0)
                throw new ToolStop("The selection has only joint lines, the proof info bar or check marks (thin lines, open shapes, overlaps). Select the artwork to cut.");
        }

        private static void TextToCurves(Document tmp)
        {
            foreach (var s in PlotDraw.Deep(tmp.ActivePage.Shapes.All()))
                if (s.Type == cdrShapeType.cdrTextShape) { try { s.ConvertToCurves(); } catch (Exception ex) { Log.Write("tools: text kept as text: " + ex.Message); } }
        }

        // granite and other pattern fills become a plain mid gray; pictures are taken out (temporary copy only)
        private static void Grayscale(Document tmp)
        {
            foreach (var s in PlotDraw.Deep(tmp.ActivePage.Shapes.All()))
            {
                try
                {
                    if (PlotDraw.IsPicture(s)) s.Delete();
                    else if (s.Type != cdrShapeType.cdrGroupShape && PlotDraw.HasGranite(s) && s.Fill.Type != cdrFillType.cdrUniformFill) s.Fill.ApplyUniformFill(ToolKit.Gray(50));
                }
                catch (Exception ex) { Log.Write("tools: grayscale copy skipped a shape: " + ex.Message); }
            }
        }

        // ------------------------------------------------------------------ pictures

        /// <summary>The selection as a JPEG <paramref name="width"/> pixels wide, at JPEG quality 90.</summary>
        public static void Picture(int width)
        {
            var sel = ToolKit.Selection(1, "Select the artwork to export first.");
            var doc = ToolKit.Doc;
            var b = ToolKit.Look(d => PlotBox.Of(sel));
            if (b.W <= 0.001 || b.H <= 0.001) throw new ToolStop("The selection has no size to export.");
            int height = Math.Max(1, (int)Math.Round(width * b.H / b.W));
            int dpi = Math.Max(1, (int)Math.Round(width / b.W));
            var file = ToolPaths.Free(Folder("Pictures"), ToolPaths.DocName(doc), ".jpg");
            ExportFilter f = doc.ExportBitmap(file, cdrFilter.cdrJPEG, cdrExportRange.cdrSelection, cdrImageType.cdrRGBColorImage,
                                              width, height, dpi, dpi, cdrAntiAliasingType.cdrNormalAntiAliasing, false, false, true, false, cdrCompressionType.cdrCompressionNone);
            JpegQuality(f, PictureQuality);
            f.Finish();
            if (!File.Exists(file)) throw new ToolStop("CorelDRAW did not write the picture.");
            Done("Export a picture", file, width + " × " + height + " pixels.");
        }

        // the JPEG filter's settings are only reachable late-bound: Compression is 100 - quality (0 = best)
        private static void JpegQuality(ExportFilter f, int quality)
        {
            dynamic jf = f;
            try { jf.Compression = 100 - quality; } catch (Exception ex) { Log.Write("tools: JPEG quality not set: " + ex.Message); }
            try { jf.Progressive = false; } catch { }
            try { jf.Optimized = true; } catch { }
        }

        // ------------------------------------------------------------------ quick print

        /// <summary>
        /// Prints a temporary copy of the selection, scaled to fit plot.print-width × plot.print-height, to the default
        /// printer at 300 dpi. Cancelling the copies question stops quietly.
        /// </summary>
        public static void Print()
        {
            var sel = ToolKit.Selection(1, "Select the artwork to print first.");
            var copies = ToolDialogs.AskNumber("Quick print", "How many copies?", 1, "", 1, 99);
            if (copies == null) return;
            int n = (int)Math.Round(copies.Value);
            double pw = ToolSettings.Number("plot.print-width"), ph = ToolSettings.Number("plot.print-height");
            ToolKit.Look(d => { OnCopy(d, sel, tmp => PrintCopy(tmp, n, pw, ph)); return 0; });
            Log.Write("tools: quick print sent, " + n + " copies");
        }

        private static void PrintCopy(Document tmp, int copies, double pw, double ph)
        {
            var page = tmp.ActivePage;
            var all = page.Shapes.All();
            var b = PlotBox.Of(all);
            if (b.W <= 0.001 || b.H <= 0.001) throw new ToolStop("The selection has no size to print.");
            bool wide = b.W >= b.H;
            double w = wide ? Math.Max(pw, ph) : Math.Min(pw, ph), h = wide ? Math.Min(pw, ph) : Math.Max(pw, ph);
            double k = Math.Min(w / b.W, h / b.H);
            all.Stretch(k, k, true);
            page.SetSize(w, h);
            var nb = PlotBox.Of(all);
            all.Move(page.CenterX - nb.CX, page.CenterY - nb.CY);

            var ps = tmp.PrintSettings;
            try { var p = ToolKit.App.Printers.Default; if (p != null) ps.Printer = p; } catch (Exception ex) { Log.Write("tools: default printer not found: " + ex.Message); }
            ps.Copies = copies;
            ps.PrintRange = PrnPrintRange.prnCurrentPage;
            try { ps.PaperOrientation = wide ? PrnPaperOrientation.prnPaperLandscape : PrnPaperOrientation.prnPaperPortrait; } catch { }
            try { ps.Layout.Placement = PrnPlaceType.prnPlaceCenterPage; } catch { }
            try { ps.Options.RasterizePage = true; ps.Options.RasterizeResolution = PrintDpi; } catch (Exception ex) { Log.Write("tools: print resolution not set: " + ex.Message); }
            ps.PrintOut();
        }

        // ------------------------------------------------------------------ size and area

        /// <summary>The selection's width × height and square feet. Prices are set in DeepCarve.</summary>
        public static void Area()
        {
            var sel = ToolKit.Selection(1, "Select the shape to measure first.");
            var b = ToolKit.Look(d => PlotBox.Of(sel));
            double sqft = b.W * b.H / 144.0;
            ToolDialogs.Info("Size and area",
                ToolDialogs.Num(Math.Round(b.W, 3)) + " × " + ToolDialogs.Num(Math.Round(b.H, 3)) + " in  (" + Feet(b.W) + " × " + Feet(b.H) + ")\n" +
                "Area: " + sqft.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " sq ft\n\n" +
                "This is the bounding box of the selection. Prices are set in DeepCarve.");
        }

        // 45.5 -> 3' 9 1/2"
        private static string Feet(double inches)
        {
            var eighths = (int)Math.Round(inches * 8);
            int ft = eighths / 96, rest = eighths % 96, whole = rest / 8, frac = rest % 8;
            string f = frac == 0 ? "" : frac % 4 == 0 ? " 1/2" : frac % 2 == 0 ? " " + frac / 2 + "/4" : " " + frac + "/8";
            return ft + "' " + whole + f + "\"";
        }

        // ------------------------------------------------------------------ temporary copies

        /// <summary>
        /// Runs <paramref name="work"/> on a temporary document holding a copy of <paramref name="shapes"/> (in inches),
        /// then closes it unsaved and goes back to <paramref name="doc"/>. The drawing itself is never touched.
        /// </summary>
        private static void OnCopy(Document doc, ShapeRange shapes, Action<Document> work)
        {
            Document tmp = null;
            try
            {
                tmp = shapes.CreateDocumentFrom(true);
                if (tmp == null) throw new ToolStop("CorelDRAW could not make a temporary copy to export.");
                tmp.Unit = cdrUnit.cdrInch;
                work(tmp);
            }
            finally
            {
                if (tmp != null) { try { tmp.Dirty = false; tmp.Close(); } catch (Exception ex) { Log.Write("tools: temporary copy not closed: " + ex.Message); } }
                try { doc.Activate(); } catch { }
                ToolKit.Redraw();
            }
        }

        // the temporary page fitted to its artwork plus a margin
        private static void FitPage(Document tmp, double margin)
        {
            var page = tmp.ActivePage;
            var all = page.Shapes.All();
            var b = PlotBox.Of(all);
            page.SetSize(Math.Max(0.1, b.W + 2 * margin), Math.Max(0.1, b.H + 2 * margin));
            b = PlotBox.Of(all);   // SetSize shifts the shapes' coordinates: measure again
            all.Move(page.CenterX - b.CX, page.CenterY - b.CY);
        }
    }
}
