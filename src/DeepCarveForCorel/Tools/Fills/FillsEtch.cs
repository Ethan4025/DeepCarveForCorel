using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The etched portrait or scene panel: the selected photo is turned into an etching preview (light grays scratched
    /// into black polished granite) on a black panel, tagged Laser etching or Hand diamond etching. The photo itself is
    /// kept, hidden, at the back of the group (tagged DeepCarvePlot = "omit"), so the etching can be made again. Warns when
    /// the granite under the panel is too light for an etching to show well.
    ///
    /// Tags: the group "DeepCarveEtch" = "1" and DeepCarveLook = the etching type (not DeepCarveEngrave,
    /// so the letter count never takes the panel for lettering in curves); its parts "DeepCarveEtchPart" =
    /// "panel", "etching" or "photo". The etching picture is saved in Documents\DeepCarve\Library\Etchings.
    /// </summary>
    internal static class FillsEtch
    {
        public const string Tag = "DeepCarveEtch";
        public const string PartTag = "DeepCarveEtchPart";
        internal const string MarginKey = "fills.etch-margin";
        internal const string LightKey = "fills.etch-light-limit";
        internal const string DpiKey = "fills.etch-dpi";
        private const string LastKey = "fills.etch-last";
        private const int MaxPixels = 3000;

        private static readonly string[] Types = { EngravingTypes.LaserEtching, EngravingTypes.HandEtching };
        private static readonly string[] Panels = { "Rectangle", "Rounded rectangle", "Oval", "No panel (etched straight on the stone)" };

        internal static void Run(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the placed photo first (File > Import puts it on the page).");
            if (sel.Count != 1) throw new ToolStop("Select just the one photo to etch.");
            var photo = sel[1];
            if (ToolKit.GetTag(photo, Tag) == "1") throw new ToolStop("This is already an etched panel. To make it again, ungroup it (the photo is the hidden shape at the back), delete the rest, then use this tool on the photo.");
            if (!FillsSpecial.IsBitmap(photo)) throw new ToolStop("Select a photo (a picture placed with File > Import), not a group, text or drawing.");
            if (!FillsSpecial.Editable(photo)) throw new ToolStop("The photo is locked (or on a locked layer). Unlock it first.");

            var last = ToolSettings.Text(LastKey, "0|0");
            var parts = last.Split('|');
            int lastType = parts.Length > 0 && int.TryParse(parts[0], out var t0) ? t0 : 0;
            int lastPanel = parts.Length > 1 && int.TryParse(parts[1], out var p0) ? p0 : 0;
            double margin = ToolSettings.Number(MarginKey, 0.5);
            var r = ToolDialogs.Form("Etched portrait panel", "Turn the selected photo into an etching preview on a black panel.",
                new FormField { Key = "type", Label = "Etching", Kind = "choice", Options = Types, Value = Math.Max(0, Math.Min(Types.Length - 1, lastType)),
                                Help = "Listed on the proof as the engraving type." },
                new FormField { Key = "panel", Label = "Panel shape", Kind = "choice", Options = Panels, Value = Math.Max(0, Math.Min(Panels.Length - 1, lastPanel)) },
                new FormField { Key = "margin", Label = "Black border around the photo", Kind = "length", Value = margin, Min = 0, Max = 12 },
                new FormField { Key = "invert", Label = "Reverse light and dark (for a negative or a drawing)", Kind = "check", Value = false });
            if (r == null) return;
            int type = (int)r["type"], panel = (int)r["panel"];
            margin = Convert.ToDouble(r["margin"]);
            bool invert = (bool)r["invert"];
            ToolSettings.SetText(LastKey, type + "|" + panel);
            ToolSettings.SetNumber(MarginKey, margin);
            var etchType = Types[Math.Max(0, Math.Min(Types.Length - 1, type))];

            var doc = ToolKit.Doc;
            var folder = ToolPaths.Own(Path.Combine("Library", "Etchings"));
            var file = ToolPaths.Free(folder, ToolPaths.DocName(doc) + " etching", ".png");
            Shape made = null;
            string warning = null;
            ToolKit.Run("Etched portrait panel", d =>
            {
                photo.GetBoundingBox(out double x, out double y, out double w, out double h);
                if (w <= 0.01 || h <= 0.01) throw new ToolStop("The photo has no size.");
                Etch(d, photo, file, w, h, invert);
                var layer = photo.Layer;
                var etching = Import(d, layer, file);
                etching.SetBoundingBox(x, y, w, h, false, cdrReferencePoint.cdrBottomLeft);
                ToolKit.SetTag(etching, PartTag, "etching");
                try { etching.Name = "Etching"; } catch { }

                var range = ToolKit.App.CreateShapeRange();
                Shape back = null;
                if (panel < 3)
                {
                    double px = x - margin, py = y - margin, pw = w + 2 * margin, ph = h + 2 * margin;
                    if (panel == 2) back = layer.CreateEllipse2(px + pw / 2, py + ph / 2, pw / 2, ph / 2);
                    else back = layer.CreateRectangle2(px, py, pw, ph, panel == 1 ? Math.Min(pw, ph) * 0.12 : 0, panel == 1 ? Math.Min(pw, ph) * 0.12 : 0,
                                                       panel == 1 ? Math.Min(pw, ph) * 0.12 : 0, panel == 1 ? Math.Min(pw, ph) * 0.12 : 0);
                    back.Fill.ApplyUniformFill(ToolKit.Gray(100));
                    back.Outline.SetNoOutline();
                    ToolKit.SetTag(back, PartTag, "panel");
                    try { back.Name = "Etched panel"; } catch { }
                }
                if (back != null) back.OrderBackOf(etching);
                photo.OrderBackOf(back ?? etching);
                try { photo.Visible = false; } catch { }
                ToolKit.SetTag(photo, PartTag, "photo");
                ToolKit.SetTag(photo, PlotDraw.Tag, "omit");
                ToolKit.SetTag(etching, PlotDraw.Tag, "omit");
                range.Add(etching);
                if (back != null) range.Add(back);
                range.Add(photo);
                made = range.Group();
                try { made.Name = etchType + " panel"; } catch { }
                ToolKit.SetTag(made, Tag, "1");
                EngravingTypes.SetLook(made, etchType);
                warning = LightGraniteWarning(d, made);
            });
            Log.Write("tools: etched panel made (" + etchType + ")");
            try { made?.CreateSelection(); } catch { }
            if (warning != null) ToolDialogs.Info("Etched portrait panel", warning);
        }

        // ------------------------------------------------------------ the etching picture

        // the photo as CorelDRAW shows it (crop, turn and all), made into light-gray-on-black
        private static void Etch(Document d, Shape photo, string file, double w, double h, bool invert)
        {
            int dpi = (int)Math.Round(Math.Max(72, Math.Min(600, ToolSettings.Number(DpiKey, 200))));
            dpi = (int)Math.Max(36, Math.Min(dpi, MaxPixels / Math.Max(w, h)));
            var tmp = Path.Combine(Path.GetTempPath(), "deepcarve-etch-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                d.ClearSelection();
                photo.CreateSelection();
                var f = d.ExportBitmap(tmp, cdrFilter.cdrPNG, cdrExportRange.cdrSelection, cdrImageType.cdrRGBColorImage, 0, 0, dpi, dpi,
                                       cdrAntiAliasingType.cdrNormalAntiAliasing, false, false, true, false, cdrCompressionType.cdrCompressionNone);
                f.Finish();
                if (!File.Exists(tmp)) throw new ToolStop("CorelDRAW did not save a copy of the photo to etch.");
                BitmapSource src;
                using (var fs = File.OpenRead(tmp))
                    src = BitmapFrame.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var gray = new FormatConvertedBitmap(src, PixelFormats.Gray8, null, 0);
                int n = gray.PixelWidth, m = gray.PixelHeight;
                var px = new byte[n * m];
                gray.CopyPixels(px, n, 0);
                var outPx = Tone(px, n, m, invert);
                var bmp = BitmapSource.Create(n, m, dpi, dpi, PixelFormats.Gray8, null, outPx, n);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                var part = file + ".tmp";
                using (var fs = File.Create(part)) enc.Save(fs);
                if (File.Exists(file)) File.Delete(file);
                File.Move(part, file);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        /// <summary>
        /// The etching tone: the photo's grays stretched to its own darkest and lightest (1% cut at each end), a little
        /// sharper, and laid between near-black (unetched polish) and light gray (the brightest scratches are never white).
        /// </summary>
        internal static byte[] Tone(byte[] px, int w, int h, bool invert)
        {
            var hist = new int[256];
            foreach (var b in px) hist[b]++;
            int total = px.Length, cut = Math.Max(1, total / 100), lo = 0, hi = 255, acc = 0;
            for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc >= cut) { lo = i; break; } }
            acc = 0;
            for (int i = 255; i >= 0; i--) { acc += hist[i]; if (acc >= cut) { hi = i; break; } }
            if (hi - lo < 16) { lo = 0; hi = 255; }
            var o = new byte[px.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    double v = px[i];
                    // light sharpening (unsharp, 4 neighbours)
                    if (x > 0 && y > 0 && x < w - 1 && y < h - 1)
                    {
                        double blur = (px[i - 1] + px[i + 1] + px[i - w] + px[i + w]) / 4.0;
                        v = v + 0.6 * (v - blur);
                    }
                    double t = Math.Max(0, Math.Min(1, (v - lo) / (hi - lo)));
                    if (invert) t = 1 - t;
                    t = Math.Pow(t, 1.15);
                    o[i] = (byte)Math.Round(10 + t * (228 - 10));
                }
            return o;
        }

        private static Shape Import(Document d, Layer layer, string file)
        {
            int before = layer.Shapes.Count;
            d.ClearSelection();
            layer.Import(file);
            int added = layer.Shapes.Count - before;
            if (added >= 1) return layer.Shapes[1];
            var got = d.SelectionRange;
            if (got == null || got.Count == 0) throw new ToolStop("The etching picture did not come in. It is saved at " + file + ".");
            return got[1];
        }

        // ------------------------------------------------------------ is the granite dark enough?

        /// <summary>
        /// A warning when the granite under the panel is lighter than the setting allows (measured from the granite's
        /// Polish picture), or null. Granites not in the library, and plain grays, are not judged.
        /// </summary>
        private static string LightGraniteWarning(Document d, Shape panel)
        {
            try
            {
                panel.GetBoundingBox(out double x, out double y, out double w, out double h);
                double cx = x + w / 2, cy = y + h / 2;
                GraniteTag best = null;
                double bestArea = double.MaxValue;
                foreach (var s in FillsGranite.Parts(FillsGranite.PageShapes(d.ActivePage)))
                {
                    var t = FillsGranite.ReadTag(s);
                    if (!FillsGranite.IsGranite(t)) continue;
                    s.GetBoundingBox(out double sx, out double sy, out double sw, out double sh);
                    if (cx < sx || cx > sx + sw || cy < sy || cy > sy + sh) continue;
                    if (sw * sh <= w * h) continue;   // smaller than the panel: not what it sits on
                    if (sw * sh < bestArea) { bestArea = sw * sh; best = t; }
                }
                if (best == null) return null;
                var g = FillsLibrary.Find(best.Key) ?? FillsLibrary.FindByName(best.Name);
                var file = g?.File(GraniteFinish.Polish, true);
                if (file == null) return null;
                double light = Lightness(file);
                double limit = ToolSettings.Number(LightKey, 35);
                Log.Write("tools: etched panel on " + g.Name + ", lightness " + Math.Round(light) + "%");
                if (light <= limit) return null;
                return g.Name + " is a light granite (about " + Math.Round(light) + "% light). An etching shows best on black or very dark granite: " +
                       "on this stone it will be hard to see. Think about a black granite insert for the etching.";
            }
            catch (Exception ex) { Log.Write("tools: granite lightness not checked: " + ex.Message); return null; }
        }

        /// <summary>The average lightness of a picture, 0..100 (read small).</summary>
        internal static double Lightness(string file)
        {
            var img = new System.Windows.Media.Imaging.BitmapImage();
            using (var fs = File.OpenRead(file))
            {
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.DecodePixelWidth = 64;
                img.StreamSource = fs;
                img.EndInit();
            }
            var gray = new FormatConvertedBitmap(img, PixelFormats.Gray8, null, 0);
            int n = gray.PixelWidth, m = gray.PixelHeight;
            var px = new byte[n * m];
            gray.CopyPixels(px, n, 0);
            return px.Length == 0 ? 0 : px.Average(b => (double)b) * 100.0 / 255.0;
        }
    }
}
