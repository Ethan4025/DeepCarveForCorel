using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One finish swatch: a proof look for a stone surface that the granite library has no picture for.</summary>
    internal sealed class FinishSwatch
    {
        public string Name;
        /// <summary>The picture's file name in Documents\DeepCarve\Library\Finishes.</summary>
        public string File;
        /// <summary>How the picture is drawn (see <see cref="FillsFinishes"/>).</summary>
        public string Kind;
        /// <summary>The base color, R G B.</summary>
        public int[] Rgb;
        /// <summary>One line for the list.</summary>
        public string Tip;
    }

    /// <summary>
    /// More finish swatches next to the shop grays: blued frost, steel-shot frost, stippled, bush-hammered (axed),
    /// rock pitch edge and buffed polish. Each is DeepCarve's own 4-inch seamless picture, drawn once into
    /// Documents\DeepCarve\Library\Finishes, put on shapes as a picture pattern and kept on
    /// the shape as the tag "DeepCarveFinish" (JSON: finish, the gray K it had, and any granite tag it carried, so taking
    /// the swatch off gives everything back).
    /// </summary>
    internal static class FillsFinishes
    {
        public const string Tag = "DeepCarveFinish";
        internal const string TileKey = "fills.finish-tile";
        internal const string LastKey = "fills.finish-last";
        private const int Pixels = 600;   // 150 px per inch on a 4-inch tile

        public static readonly FinishSwatch[] All =
        {
            new FinishSwatch { Name = "Blued frost", File = "BluedFrost.jpg", Kind = "frost", Rgb = new[] { 176, 190, 210 },
                Tip = "Light blue-gray frost (blasted and blued)." },
            new FinishSwatch { Name = "Steel-shot frost", File = "SteelShotFrost.jpg", Kind = "shot", Rgb = new[] { 200, 200, 197 },
                Tip = "Fine, even light-gray frost." },
            new FinishSwatch { Name = "Stippled", File = "Stippled.jpg", Kind = "stipple", Rgb = new[] { 176, 175, 172 },
                Tip = "Gray with small point-tool marks." },
            new FinishSwatch { Name = "Bush-hammered (axed)", File = "BushHammered.jpg", Kind = "axed", Rgb = new[] { 186, 184, 179 },
                Tip = "Light gray with fine parallel axe lines." },
            new FinishSwatch { Name = "Rock pitch edge", File = "RockPitch.jpg", Kind = "rock", Rgb = new[] { 142, 140, 136 },
                Tip = "Rough split rock with light and shadow." },
            new FinishSwatch { Name = "Buffed polish", File = "BuffedPolish.jpg", Kind = "buffed", Rgb = new[] { 92, 92, 95 },
                Tip = "Dull, soft-sheen polish (darker and smooth)." },
        };

        public static FinishSwatch Find(string name) => All.FirstOrDefault(f => f.Name.Equals((name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

        // ------------------------------------------------------------ tags

        /// <summary>The finish swatch kept on a shape, or null (also when the shape no longer shows the swatch, e.g. after Ctrl+Z).</summary>
        public static string Of(Shape s)
        {
            var json = ToolKit.GetTag(s, Tag);
            if (string.IsNullOrWhiteSpace(json) || !ShowsSwatch(s)) return null;
            try { return (string)JObject.Parse(json)["finish"]; } catch { return null; }
        }

        /// <summary>
        /// True while the shape shows a finish swatch picture. Tags are not covered by CorelDRAW's undo: after Ctrl+Z the
        /// swatch's tag can stay on a shape that shows its granite or gray again, and then the fill wins. When the picture's
        /// file can't be read, a picture fill counts as the swatch.
        /// </summary>
        public static bool ShowsSwatch(Shape s)
        {
            try
            {
                if (s.Fill.Type != cdrFillType.cdrPatternFill) return false;
                string file = null;
                try { file = s.Fill.Pattern.FilePath; } catch { }
                if (string.IsNullOrWhiteSpace(file)) return true;
                var name = Path.GetFileName(file.Trim());
                return All.Any(f => f.File.Equals(name, StringComparison.OrdinalIgnoreCase));
            }
            catch { return true; }
        }

        /// <summary>
        /// The granite tag (JSON) a finish swatch kept, when the shape no longer shows the swatch (an undone Finish swatch
        /// took the granite tag off and kept it here); null otherwise. Read by <see cref="FillsGranite.ReadTag"/>.
        /// </summary>
        internal static string StaleGranite(Shape s)
        {
            var json = ToolKit.GetTag(s, Tag);
            if (string.IsNullOrWhiteSpace(json) || ShowsSwatch(s)) return null;
            try { return (string)JObject.Parse(json)["granite"]; } catch { return null; }
        }

        /// <summary>
        /// The finish swatches used in these shapes (also inside groups and PowerClips), each once, in the list's order.
        /// For the proof info bar or the quote.
        /// </summary>
        public static List<string> In(IEnumerable<Shape> shapes)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var s in FillsGranite.Parts(shapes ?? Enumerable.Empty<Shape>()))
                {
                    var f = Of(s);
                    if (f != null) found.Add(f);
                }
            }
            catch (Exception ex) { Log.Write("tools: finish swatches not read: " + ex.Message); }
            var list = All.Select(f => f.Name).Where(found.Contains).ToList();
            list.AddRange(found.Where(f => !list.Contains(f, StringComparer.OrdinalIgnoreCase)).OrderBy(f => f));
            return list;
        }

        // ------------------------------------------------------------ the tool

        /// <summary>
        /// "Finish swatch…": asks which finish, then puts it on every fillable part of the selection (one undo step).
        /// Granite pieces themselves are left alone (their own granite keeps them pieces): draw the face, panel or edge
        /// as its own shape. "No finish swatch" takes the swatch off again.
        /// </summary>
        internal static void Run(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the face, panel, edge or lettering that gets the finish first.");
            var top = FillsSpecial.TopLevel(sel);
            if (top.Count == 0) throw new ToolStop("Select the face, panel, edge or lettering that gets the finish first.");
            var labels = new List<string> { "No finish swatch (take it off)" };
            labels.AddRange(All.Select(f => f.Name + " — " + f.Tip));
            var last = ToolSettings.Text(LastKey, All[0].Name);
            int pick = Math.Max(0, Array.FindIndex(All, f => f.Name.Equals(last, StringComparison.OrdinalIgnoreCase)) + 1);
            var r = ToolDialogs.Form("Finish swatch", "Which finish does the selection show on the proof?",
                new FormField
                {
                    Key = "finish", Label = "Finish", Kind = "choice", Options = labels.ToArray(), Value = pick,
                    Help = "A granite remembered on these shapes is kept with the swatch and comes back when the swatch is taken off."
                });
            if (r == null) return;
            int chosen = (int)r["finish"];
            if (chosen < 0 || chosen > All.Length) return;
            if (chosen == 0) { Remove(top); return; }
            var swatch = All[chosen - 1];
            ToolSettings.SetText(LastKey, swatch.Name);
            var file = FileOf(swatch);
            double tile = ToolSettings.Number(TileKey, 4);
            if (tile <= 0) tile = 4;

            var pieces = new HashSet<int>(FillsPerPiece.PieceIds(ToolKit.Doc, ToolKit.Doc.ActivePage));
            int done = 0, locked = 0, skippedPieces = 0;
            ToolKit.Run("Finish: " + swatch.Name, d =>
            {
                foreach (var s in top)
                {
                    if (!FillsSpecial.Editable(s)) { locked++; continue; }
                    int id = 0;
                    try { id = s.StaticID; } catch { }
                    if (pieces.Contains(id)) { skippedPieces++; continue; }
                    foreach (var part in FillsGranite.Parts(new[] { s }))
                    {
                        if (!FillsSpecial.CanFill(part) || ToolKit.IsLocked(part) || !FillsGranite.OnUsableLayer(part)) continue;
                        if (EngravingTypes.PartOf(part) == "letters" || FillsSpecial.IsBitmap(part)) continue;
                        try { Put(part, swatch, file, tile); done++; }
                        catch (Exception ex) { Log.Write("tools: finish swatch skipped a part: " + ex.Message); }
                    }
                }
                if (done > 0) FillsGranite.MarkDoc(d);
            });
            Log.Write("tools: finish " + swatch.Name + " on " + done + " shapes");
            var notes = new List<string>();
            if (skippedPieces > 0) notes.Add(FillsActions.Shapes(skippedPieces) + " left alone: a granite piece keeps its granite. Draw the face, panel or edge as its own shape and give that the finish.");
            if (locked > 0) notes.Add(FillsActions.Shapes(locked) + " locked, left as they were.");
            if (done == 0) throw new ToolStop(notes.Count > 0 ? string.Join("\n", notes) : "Nothing in the selection can take a finish.");
            if (notes.Count > 0) ToolDialogs.Info("Finish swatch", swatch.Name + " on " + FillsActions.Shapes(done) + ".\n" + string.Join("\n", notes));
        }

        // one fillable shape: the old gray and granite tag are kept in our tag (the granite tools then leave it alone)
        private static void Put(Shape s, FinishSwatch swatch, string file, double tile)
        {
            var old = ToolKit.GetTag(s, Tag);
            JObject o = null;
            if (!string.IsNullOrEmpty(old) && ShowsSwatch(s)) { try { o = JObject.Parse(old); } catch { } }
            if (o == null)
            {
                // fresh (or a swatch tag left over from an undo: what the shape shows now is what comes back)
                o = new JObject { ["was"] = ToolKit.GrayK(s) };
                var tag = FillsGranite.ReadTag(s);
                if (tag != null) o["granite"] = Newtonsoft.Json.JsonConvert.SerializeObject(tag);
            }
            o["finish"] = swatch.Name;
            s.Fill.ApplyPatternFill(cdrPatternFillType.cdrBitmapPattern, file);
            var p = s.Fill.Pattern;
            p.TransformWithShape = false;
            p.TileWidth = tile;
            p.TileHeight = tile;
            FillsGranite.WriteTag(s, null);
            ToolKit.SetTag(s, Tag, o.ToString(Newtonsoft.Json.Formatting.None));
        }

        private static void Remove(List<Shape> top)
        {
            int done = 0;
            ToolKit.Run("Take the finish swatch off", d =>
            {
                foreach (var s in top)
                {
                    if (!FillsSpecial.Editable(s)) continue;
                    foreach (var part in FillsGranite.Parts(new[] { s }))
                    {
                        var json = ToolKit.GetTag(part, Tag);
                        if (string.IsNullOrEmpty(json) || ToolKit.IsLocked(part)) continue;
                        if (!ShowsSwatch(part))
                        {
                            // left over from an undo: the shape already shows its own fill, only the old mark goes
                            var back = FillsGranite.ReadTag(part);
                            ToolKit.SetTag(part, Tag, null);
                            if (back != null) FillsGranite.WriteTag(part, back);
                            continue;
                        }
                        JObject o = null;
                        try { o = JObject.Parse(json); } catch { }
                        int k = (int?)o?["was"] ?? -1;
                        var granite = (string)o?["granite"];
                        // "was" is the finish key: a finish comes back as its shade in use (blue or gray, FinishShades)
                        try { part.Fill.ApplyUniformFill(ToolKit.Shade(k >= 0 ? k : FillsFinish.K(GraniteFinish.Polish))); } catch { }
                        ToolKit.SetTag(part, Tag, null);
                        if (!string.IsNullOrEmpty(granite)) ToolKit.SetTag(part, FillsGranite.TagName, granite);
                        done++;
                    }
                }
                if (done > 0) FillsGranite.MarkDoc(d);
            });
            if (done == 0) throw new ToolStop("Nothing in the selection has a finish swatch.");
        }

        // ------------------------------------------------------------ the pictures

        /// <summary>The swatch's picture, drawn the first time it is needed.</summary>
        public static string FileOf(FinishSwatch f)
        {
            var path = Path.Combine(ToolPaths.Own(Path.Combine("Library", "Finishes")), f.File);
            if (!File.Exists(path)) Draw(path, f);
            return path;
        }

        private static void Draw(string path, FinishSwatch f)
        {
            const int n = Pixels;
            var rnd = new Random(f.File.Aggregate(17, (h, c) => h * 31 + c));
            var px = new byte[n * n * 3];
            double[,] h1 = null;
            switch (f.Kind)
            {
                case "rock": h1 = Field(n, rnd, new[] { 3, 6, 12, 24, 48, 96 }, 0.6); break;
                case "buffed": h1 = Field(n, rnd, new[] { 4, 8, 16 }, 0.5); break;
                default: h1 = Field(n, rnd, new[] { 8, 16, 32, 64 }, 0.55); break;
            }
            var grain = new double[n, n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) grain[x, y] = rnd.NextDouble();
            // axe lines: one value per column, smoothed a little, so the strokes run top to bottom
            var cols = new double[n];
            for (int x = 0; x < n; x++) cols[x] = rnd.NextDouble();
            var lines = new double[n];
            for (int x = 0; x < n; x++) lines[x] = (cols[x] * 2 + cols[(x + 1) % n] + cols[(x + n - 1) % n]) / 4.0;
            // stipple dots (they wrap at the edges)
            var dots = new double[n, n];
            if (f.Kind == "stipple")
            {
                for (int i = 0; i < 2600; i++)
                {
                    int cx = rnd.Next(n), cy = rnd.Next(n);
                    double r = 1.2 + rnd.NextDouble() * 1.8;
                    int ri = (int)Math.Ceiling(r);
                    for (int dy = -ri; dy <= ri; dy++)
                        for (int dx = -ri; dx <= ri; dx++)
                        {
                            double dd = Math.Sqrt(dx * dx + dy * dy);
                            if (dd > r) continue;
                            int xx = (cx + dx + n) % n, yy = (cy + dy + n) % n;
                            dots[xx, yy] = Math.Max(dots[xx, yy], 1 - dd / (r + 0.5));
                        }
                }
            }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double v = h1[x, y], g = grain[x, y] - 0.5, f2;
                    switch (f.Kind)
                    {
                        case "frost": f2 = 0.92 + 0.14 * (v - 0.5) + 0.20 * g; break;
                        case "shot": f2 = 0.95 + 0.06 * (v - 0.5) + 0.26 * g; break;
                        case "stipple": f2 = 0.98 + 0.10 * (v - 0.5) + 0.08 * g - 0.45 * dots[x, y]; break;
                        case "axed": f2 = 0.96 + 0.10 * (v - 0.5) + 0.22 * (lines[x] - 0.5) + 0.10 * g; break;
                        case "rock":
                            {
                                // light from the top left on the rough surface
                                double slope = h1[(x + n - 2) % n, (y + n - 2) % n] - h1[(x + 2) % n, (y + 2) % n];
                                f2 = 0.95 + 0.55 * (v - 0.5) + 6.0 * slope + 0.08 * g;
                                break;
                            }
                        case "buffed": f2 = 0.97 + 0.06 * (v - 0.5) + 0.03 * Math.Sin(2 * Math.PI * (x + y) / (double)n) + 0.02 * g; break;
                        default: f2 = 1; break;
                    }
                    int i = (y * n + x) * 3;
                    px[i] = Clamp(f.Rgb[2] * f2); px[i + 1] = Clamp(f.Rgb[1] * f2); px[i + 2] = Clamp(f.Rgb[0] * f2);   // BGR
                }
            var bmp = BitmapSource.Create(n, n, 150, 150, System.Windows.Media.PixelFormats.Bgr24, null, px, n * 3);
            var enc = new JpegBitmapEncoder { QualityLevel = 92 };
            enc.Frames.Add(BitmapFrame.Create(bmp));
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp)) enc.Save(fs);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            Log.Write("tools: drew " + Path.GetFileName(path));
        }

        // smooth noise that wraps at the edges (0..1), several sizes added
        private static double[,] Field(int n, Random rnd, int[] grids, double falloff)
        {
            var lattices = grids.Select(g => Lattice(g, rnd)).ToArray();
            var f = new double[n, n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double v = 0, amp = 1, total = 0;
                    foreach (var g in lattices) { v += amp * Sample(g, x / (double)n, y / (double)n); total += amp; amp *= falloff; }
                    f[x, y] = v / total;
                }
            return f;
        }

        private static double[,] Lattice(int size, Random rnd)
        {
            var g = new double[size, size];
            for (int i = 0; i < size; i++) for (int j = 0; j < size; j++) g[i, j] = rnd.NextDouble();
            return g;
        }

        private static double Sample(double[,] g, double u, double v)
        {
            int size = g.GetLength(0);
            double x = u * size, y = v * size;
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            double fx = Smooth(x - x0), fy = Smooth(y - y0);
            int x1 = (x0 + 1) % size, y1 = (y0 + 1) % size;
            x0 %= size; y0 %= size;
            double a = g[x0, y0] + (g[x1, y0] - g[x0, y0]) * fx;
            double b = g[x0, y1] + (g[x1, y1] - g[x0, y1]) * fx;
            return a + (b - a) * fy;
        }

        private static double Smooth(double t) => t * t * (3 - 2 * t);
        private static byte Clamp(double v) => (byte)Math.Max(0, Math.Min(255, Math.Round(v)));
    }
}
