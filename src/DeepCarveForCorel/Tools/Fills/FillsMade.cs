using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeepCarve.Corel.Tools
{
    /// <summary>The pictures DeepCarve makes for a granite that has no Sawn or Rock Pitch picture of its own.</summary>
    internal enum MadeKind
    {
        /// <summary>Sawn (the Frost.fil role).</summary>
        Sawn,
        /// <summary>Rock Pitch on a top piece (the Rough.fil role: one rock face photo covering the face).</summary>
        Rock,
        /// <summary>Rock Pitch on a base wider than tall (the Horizontal.fil role: a long strip stretched to the face).</summary>
        RockAcross,
        /// <summary>Rock Pitch on a base taller than wide (the Vertical.fil role).</summary>
        RockDown
    }

    /// <summary>
    /// The Sawn and Rock Pitch pictures DeepCarve makes from a granite's Polish.fil (owner, 2026-12-12: "It is now installed
    /// on another computer, however it does not have the rock pitch or sawn finishes, it is showing the shape and texture
    /// but not the color"). Only the owner's PC has the Granite Textures folder (Frost.fil, Rough.fil, Horizontal.fil,
    /// Vertical.fil per granite); the shop's own granites (the Gemstone photos) have Polish.fil only. A granite with no real
    /// picture for Sawn or Rock Pitch (itself, a granite of the same name or a twin: SbGranites.Resolve tries those first)
    /// gets one made from its Polish.fil, the way the Steeled picture is made (<see cref="FillsSteeled"/>), so every computer
    /// shows the granite's color. A real picture always wins over a made one.
    /// <para>
    /// The recipes were measured against the 88 granites of the Granite Textures that have all of Polish.fil, Frost.fil and
    /// Rough.fil (2026-12-12): Sawn (Frost.fil) is on average 163 + 0.33 x the polished lightness (0-255), with about half
    /// the color and little texture; the rock face photo (Rough.fil) is 30 + 0.86 x the polished lightness with the full
    /// color and a strong relief (spread about 43 + 0.1 x the polished lightness); the base strips (Horizontal.fil /
    /// Vertical.fil) are 58 + 0.6 x the polished lightness with a softer relief.
    /// </para>
    /// <para>
    /// Made on first use into DeepCarve's own folder, Documents\DeepCarve\Granite Fills\Made\{gt|dc}\&lt;granite
    /// folder&gt;\Sawn.fil, Rock.fil, RockAcross.fil, RockDown.fil, each with a .txt beside it saying what it was made from
    /// (the Polish.fil's size and time, and the recipe's version): when that changes it is made again. Written to a temporary
    /// file then moved into place. Never written inside the read-only Granite Textures folder or a granite's own folder. If
    /// it cannot be made the finish has no picture (its shade), as before.
    /// </para>
    /// </summary>
    internal static class FillsMade
    {
        /// <summary>The made pictures' file names (the only names served from the cache: SbGranites.FillFile).</summary>
        public const string SawnName = "Sawn.fil", RockName = "Rock.fil", AcrossName = "RockAcross.fil", DownName = "RockDown.fil";
        // raise when the way a picture is made changes: every made picture is then made again (2: Sawn at the Granite
        // Textures' density and never above Steeled's top less 8)
        internal const int Version = 2;

        /// <summary>
        /// The width of a Granite Textures picture (1152 pixels for one tile of the granite). The made Sawn is made at least
        /// this big: a shop's Gemstone Polish.fil is 256 pixels for the same tile, and a grain made in its pixels came out
        /// about 4.5 times coarser on the stone (big soft clouds, not a fine sawn grain); the Steeled made from it too.
        /// </summary>
        internal const int TexturesWidth = 1152;

        /// <summary>
        /// The lightest a made Sawn is: Steeled's top (<see cref="FillsSteeled.TopFromFrost"/>) less 8, so the Steeled made
        /// from it is always 8 levels brighter (owner: Steeled "a little brighter then the sawn"). Steeled stops at that top
        /// so its texture shows (owner, 2026-12-11); a light granite's Sawn (163 + 0.33 x the polished lightness) would
        /// otherwise pass it from a polished lightness of about 120.
        /// </summary>
        internal const double SawnTop = FillsSteeled.TopFromFrost - 8;

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, string> Failed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Documents\DeepCarve\Granite Fills\Made (not created here).</summary>
        public static string Root => ToolPaths.OwnPath(Path.Combine("Granite Fills", "Made"));

        /// <summary>The file name of a made picture.</summary>
        public static string NameOf(MadeKind k)
        {
            switch (k)
            {
                case MadeKind.Sawn: return SawnName;
                case MadeKind.Rock: return RockName;
                case MadeKind.RockAcross: return AcrossName;
                default: return DownName;
            }
        }

        /// <summary>The made picture a file name stands for ("Rock.fil"), or null for any other name.</summary>
        public static MadeKind? KindOf(string fileName)
        {
            foreach (MadeKind k in Enum.GetValues(typeof(MadeKind)))
                if (string.Equals(fileName, NameOf(k), StringComparison.OrdinalIgnoreCase)) return k;
            return null;
        }

        /// <summary>
        /// The made picture a finish takes when the granite has no real one: Sawn the made Sawn; Rock Pitch the rock face
        /// on a top piece, on a base (<paramref name="basePiece"/>) the strip across (a wide shape) or down. Null for the
        /// other finishes (Polished, Starburst have no made picture; Steeled is made by FillsSteeled).
        /// </summary>
        public static MadeKind? KindFor(GraniteFinish f, bool wide, bool basePiece)
        {
            switch (FillsFinish.Picture(f))
            {
                case GraniteFinish.Rough: return MadeKind.Sawn;
                case GraniteFinish.Pitched: return basePiece ? (wide ? MadeKind.RockAcross : MadeKind.RockDown) : MadeKind.Rock;
                default: return null;
            }
        }

        /// <summary>The cache file under <paramref name="root"/> for a granite folder name, or null for an unsafe name.</summary>
        internal static string CachePath(string root, bool own, string folder, MadeKind k)
        {
            if (string.IsNullOrEmpty(root) || !FillsSteeled.SafeName(folder)) return null;
            return Path.Combine(root, own ? FillsSteeled.OwnSub : FillsSteeled.TexturesSub, folder, NameOf(k));
        }

        /// <summary>Where a made picture of this granite is kept, or null.</summary>
        public static string CachePath(Granite g, MadeKind k) =>
            g == null ? null : CachePath(Root, g.Own, Path.GetFileName((g.Folder ?? "").TrimEnd('\\', '/')), k);

        /// <summary>
        /// The granite key a made picture belongs to ("gt/AmericanBlack"), read from its place:
        /// ...\Granite Fills\Made\{gt|dc}\&lt;folder&gt;\Sawn.fil (also a drawing made on another PC); null for any other file.
        /// </summary>
        public static string KeyOf(string file)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(file)) return null;
                var f = file.Trim().Replace('/', '\\');
                if (KindOf(Path.GetFileName(f)) == null) return null;
                var folderDir = Path.GetDirectoryName(f);
                var subDir = Path.GetDirectoryName(folderDir ?? "");
                var madeDir = Path.GetDirectoryName(subDir ?? "");
                var folder = Path.GetFileName(folderDir ?? "");
                var sub = Path.GetFileName(subDir ?? "");
                if (!FillsSteeled.SafeName(folder) || !string.Equals(Path.GetFileName(madeDir ?? ""), "Made", StringComparison.OrdinalIgnoreCase)) return null;
                if (!string.Equals(Path.GetFileName(Path.GetDirectoryName(madeDir ?? "") ?? ""), "Granite Fills", StringComparison.OrdinalIgnoreCase)) return null;
                if (string.Equals(sub, FillsSteeled.TexturesSub, StringComparison.OrdinalIgnoreCase)) return FillsLibrary.TexturesPrefix + folder;
                if (string.Equals(sub, FillsSteeled.OwnSub, StringComparison.OrdinalIgnoreCase)) return FillsLibrary.OwnPrefix + folder;
                return null;
            }
            catch { return null; }
        }

        /// <summary>True for a Sawn or Rock Pitch picture DeepCarve made (<see cref="KeyOf"/> knows its granite).</summary>
        public static bool IsMade(string file) => KeyOf(file) != null;

        /// <summary>True when the granite has the Polish.fil its made pictures come from. No file written.</summary>
        public static bool CanMake(Granite g) => Polish(g) != null;

        private static string Polish(Granite g)
        {
            try { if (g == null) return null; var p = Path.Combine(g.Folder, "Polish.fil"); return File.Exists(p) ? p : null; } catch { return null; }
        }

        /// <summary>
        /// The made picture of a granite: the one made before when its Polish.fil and the recipe have not changed, else made
        /// now. Null when the granite has no Polish.fil or it cannot be made (the finish then shows its shade). Never throws.
        /// </summary>
        public static string For(Granite g, MadeKind k) => For(g, k, Root, FillsLibrary.TexturesRoot);

        /// <summary>As <see cref="For(Granite, MadeKind)"/> with the cache under <paramref name="root"/> (for the self-test).</summary>
        internal static string For(Granite g, MadeKind k, string root, string texturesRoot)
        {
            var polish = Polish(g);
            if (polish == null) return null;
            try
            {
                var target = CachePath(root, g.Own, Path.GetFileName((g.Folder ?? "").TrimEnd('\\', '/')), k);
                // never inside the read-only textures or the granite's own folder
                if (target == null || FillsSteeled.Inside(target, texturesRoot) || FillsSteeled.Inside(target, g.Folder)) return null;
                var stamp = Stamp(polish, k);
                lock (Gate)
                {
                    if (File.Exists(target) && ReadStamp(target) == stamp) return target;
                    if (Failed.TryGetValue(target, out var bad) && bad == stamp) return File.Exists(target) ? target : null;
                    try
                    {
                        Make(polish, target, k, g.Key);
                        WriteStamp(target, stamp);
                        Log.Write("tools: " + k + " picture made for " + g.Name);
                        return target;
                    }
                    catch (Exception ex)
                    {
                        Failed[target] = stamp;
                        Log.Write("tools: " + k + " picture not made for " + g.Name + ": " + ex.Message);
                        // an older picture made from another Polish.fil is still better than none
                        return File.Exists(target) ? target : null;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("tools: " + k + " picture not found for " + g.Name + ": " + ex.Message);
                return null;
            }
        }

        // which picture (size and time) and which way of making it
        internal static string Stamp(string polish, MadeKind k)
        {
            var fi = new FileInfo(polish);
            return "v" + Version + "|" + k + "|polish " + fi.Length + "@" + fi.LastWriteTimeUtc.Ticks.ToString("x");
        }

        private static string StampFile(string target) => Path.ChangeExtension(target, ".txt");

        private static string ReadStamp(string target)
        {
            try { var p = StampFile(target); return File.Exists(p) ? File.ReadAllText(p).Trim() : null; } catch { return null; }
        }

        private static void WriteStamp(string target, string stamp)
        {
            var p = StampFile(target);
            var tmp = p + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            File.WriteAllText(tmp, stamp);
            FillsSteeled.Swap(tmp, p);
        }

        /// <summary>Makes the picture from <paramref name="polish"/> into <paramref name="target"/> (a JPEG) through a temporary file.</summary>
        internal static void Make(string polish, string target, MadeKind k, string seed)
        {
            var made = Render(FillsSteeled.Load(polish), k, seed);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            var tmp = target + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                var enc = new JpegBitmapEncoder { QualityLevel = 90 };
                enc.Frames.Add(BitmapFrame.Create(made));
                using (var fs = File.Create(tmp)) enc.Save(fs);
                FillsSteeled.Swap(tmp, target);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        /// <summary>The made picture from the granite's polished picture (24-bit BGR), the same every time for the same seed.</summary>
        internal static BitmapSource Render(BitmapSource polish, MadeKind k, string seed)
        {
            if (polish == null) throw new ArgumentException("no picture to make it from");
            int pw = polish.PixelWidth, ph = polish.PixelHeight;
            if (pw < 2 || ph < 2 || (long)pw * ph > 40_000_000L) throw new InvalidOperationException("picture size " + pw + " x " + ph);
            var P = FillsSteeled.Pixels(polish, pw, ph);
            FillsSteeled.Means(P, out double lp, out var pc);
            double sdP = Spread(P);
            uint s0 = FillsSteeled.Fnv((seed ?? "") + "|" + k);
            double dpiX = polish.DpiX > 1 ? polish.DpiX : 96, dpiY = polish.DpiY > 1 ? polish.DpiY : 96;
            if (k != MadeKind.Sawn) return Rock(P, pw, ph, lp, pc, sdP, s0, k);
            // Sawn at the Granite Textures' density: a smaller Polish picture enlarged (the same proportions, so the same
            // tile: a tile is the granite's size in inches, whatever its pixels), and the grain sized to it
            int big = Math.Max(pw, ph), sw = pw, sh = ph;
            if (big < TexturesWidth)
            {
                double up = (double)TexturesWidth / big;
                sw = Math.Max(2, (int)Math.Round(pw * up)); sh = Math.Max(2, (int)Math.Round(ph * up));
                P = FillsSteeled.Pixels(polish, sw, sh);
                dpiX *= (double)sw / pw; dpiY *= (double)sh / ph;
            }
            return Sawn(P, sw, sh, lp, pc, sdP, s0, dpiX, dpiY, Math.Max(sw, sh) / (double)TexturesWidth);
        }

        /// <summary>
        /// Sawn: the polished picture's proportions (so it tiles as the polished one does), at least 1152 pixels across as
        /// the Granite Textures' pictures. Like a sawn granite: the granite's own color at a little over half its strength,
        /// much lighter than polished (163 + 0.33 x its lightness, never above <see cref="SawnTop"/>), its crystals at 0.4 of
        /// their contrast, and a fine even matte grain (cells 1.6 and 4 pixels of a 1152-pixel tile: <paramref name="scale"/>
        /// is the picture's size in those) that repeats with the picture; no shine.
        /// </summary>
        private static BitmapSource Sawn(byte[] P, int w, int h, double lp, double[] pc, double sdP, uint s0, double dpiX, double dpiY, double scale)
        {
            double target = Math.Min(163 + 0.33 * lp, SawnTop);
            double want = 15 + 0.26 * sdP;           // the real Frost.fil pictures' spread
            const double kd = 0.4, kc = 0.55;
            var N = new double[w * h];
            double gs = 0, gs2 = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double n = 0.6 * FillsSteeled.Value(x, y, w, h, 1.6 * scale, s0 ^ 0x9e3779b9u) + 0.4 * FillsSteeled.Value(x, y, w, h, 4 * scale, s0 ^ 0x85ebca6bu);
                    N[y * w + x] = n; gs += n; gs2 += n * n;
                }
            double gm = gs / N.Length, gsd = Math.Sqrt(Math.Max(1e-9, gs2 / N.Length - gm * gm));
            double grain = Math.Sqrt(Math.Max(0, want * want - kd * kd * sdP * sdP)) / gsd;
            var outp = new byte[w * h * 3];
            for (int j = 0; j < w * h; j++)
            {
                int i = j * 4, o = j * 3;
                double r = grain * (N[j] - gm);
                for (int c = 0; c < 3; c++)
                    outp[o + c] = Byte(target + kc * (pc[c] - lp) + kd * (P[i + c] - pc[c]) + r);
            }
            var made = BitmapSource.Create(w, h, dpiX, dpiY, PixelFormats.Bgr24, null, outp, w * 3);
            made.Freeze();
            return made;
        }

        /// <summary>
        /// Rock Pitch: a broken stone face in the granite's own color and crystals. The rock face (top pieces) is square, 512
        /// to 1152 pixels, with the polished picture repeated twice across it; the base strips are 1500 x 188 (across) and
        /// 188 x 844 (down), as the library's Horizontal.fil / Vertical.fil. The relief: chipped facets of two sizes, each
        /// lit by its own slant from the upper left, dark cracks where they meet, broad shadow pockets and a fine rough grain;
        /// on a strip also the pitched edge, lighter above an uneven shadow line. Lighter than polished (30 + 0.86 x its
        /// lightness; a strip 58 + 0.6 x), the full color, and a spread of about 43 + 0.1 x the lightness (a strip 35 +
        /// 0.03 x), as the real pictures.
        /// </summary>
        private static BitmapSource Rock(byte[] P, int pw, int ph, double lp, double[] pc, double sdP, uint s0, MadeKind k)
        {
            bool strip = k != MadeKind.Rock, down = k == MadeKind.RockDown;
            int w, h;
            if (!strip) { w = h = Math.Max(512, Math.Min(1152, Math.Max(pw, ph))); }
            else if (down) { w = 188; h = 844; }
            else { w = 1500; h = 188; }
            int len = down ? h : w, thick = down ? w : h;   // along the strip, across it (the rock face: its side)
            double target = Math.Min(strip ? 58 + 0.6 * lp : 30 + 0.864 * lp, 235);
            double want = strip ? 35 + 0.03 * lp : 43 + 0.1 * lp;
            double tile = strip ? thick * 1.4 : w / 2.0;             // one polished picture's width here
            double chip = strip ? thick * 0.55 : w / 5.0, chip2 = chip / 2.6;
            double ridgeCell = thick * 1.2;

            // the relief: a height field of scooped chips (each chip a shallow bowl, sharp ridges where two meet: a broken
            // granite face), a smaller chip inside the big ones, broad swells and a rough grain; lit from the upper left
            var H = new double[w * h];
            var E = new double[w * h];
            var Band = new double[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // the chips bent out of shape (no two alike, no rows)
                    double wx = x + chip * 0.5 * FillsSteeled.Value(x, y, w, h, chip * 1.3, s0 ^ 0x4cf5ad43u) + 6 * FillsSteeled.Value(x, y, w, h, 14, s0 ^ 0x2545f491u);
                    double wy = y + chip * 0.5 * FillsSteeled.Value(x, y, w, h, chip * 1.3, s0 ^ 0x9e6c63d0u) + 6 * FillsSteeled.Value(x, y, w, h, 14, s0 ^ 0x632be5abu);
                    Cell(wx, wy, chip, s0 ^ 0x27d4eb2fu, out double d1, out double e1, out double t1);
                    Cell(wx + 0.5 * chip2, wy, chip2, s0 ^ 0x165667b1u, out double d2, out double e2, out double t2);
                    double hh = chip * (0.35 + 0.3 * t1) * d1 * d1 + 0.3 * chip2 * (0.5 + 0.3 * t2) * d2 * d2
                                + 0.6 * chip * FillsSteeled.Value(x, y, w, h, chip * 1.7, s0 ^ 0xd3a2646cu) + 0.25 * chip * FillsSteeled.Value(x, y, w, h, chip * 0.8, s0 ^ 0x7a1f3c55u)
                                + 1.6 * FillsSteeled.Value(x, y, w, h, 9, s0 ^ 0xb5297a4du) + 0.7 * FillsSteeled.Value(x, y, w, h, 3.5, s0 ^ 0x1b56c4e9u);
                    if (strip)
                    {
                        // the pitched edge: a step down along an uneven line across the strip (the far side lower)
                        double u = down ? y : x, v = down ? x : y;
                        double line = thick * (0.58 + 0.14 * FillsSteeled.Value((int)u, 0, len, 1, ridgeCell, s0 ^ 0x5bd1e995u)
                                              + 0.05 * FillsSteeled.Value((int)u, 0, len, 1, thick * 0.25, s0 ^ 0x0b4f8a6du));
                        hh -= thick * 0.07 * (1 + Math.Tanh((v - line) / 7.0));
                        Band[y * w + x] = 0.5 * Math.Tanh(-(v - line) / 6.0);   // the pitched face above the line catches the light
                    }
                    H[y * w + x] = hh;
                    E[y * w + x] = Math.Exp(-e1 / 2.0) * (0.5 + 0.5 * t1);
                }
            var R = new double[w * h];
            double rs = 0, rs2 = 0;
            for (int y = 0; y < h; y++)
            {
                int ya = Math.Max(0, y - 1), yb = Math.Min(h - 1, y + 1);
                for (int x = 0; x < w; x++)
                {
                    int xa = Math.Max(0, x - 1), xb = Math.Min(w - 1, x + 1);
                    // the slope toward the light (upper left): lit where the surface faces it, dark where it turns away
                    double slope = (H[yb * w + xb] - H[ya * w + xa]) * 0.5;
                    double r = Math.Tanh(slope * 1.2) - 0.2 * E[y * w + x] + Band[y * w + x];
                    R[y * w + x] = r; rs += r; rs2 += r * r;
                }
            }
            double rm = rs / R.Length, rsd = Math.Sqrt(Math.Max(1e-9, rs2 / R.Length - rm * rm));
            double a = Math.Sqrt(Math.Max(0, want * want - 0.81 * sdP * sdP));
            // the granite's crystals: the polished picture repeated, a little softer
            var V = new double[w * h * 3];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double sx = (x % tile) / tile * pw, sy = (y % (tile * ph / pw)) / (tile * ph / pw) * ph;
                    int x0 = (int)sx % pw, y0 = (int)sy % ph, x1 = (x0 + 1) % pw, y1 = (y0 + 1) % ph;
                    double tx = sx - Math.Floor(sx), ty = sy - Math.Floor(sy);
                    double rn = (R[y * w + x] - rm) / rsd;
                    for (int c = 0; c < 3; c++)
                    {
                        double s = (P[(y0 * pw + x0) * 4 + c] * (1 - tx) + P[(y0 * pw + x1) * 4 + c] * tx) * (1 - ty)
                                   + (P[(y1 * pw + x0) * 4 + c] * (1 - tx) + P[(y1 * pw + x1) * 4 + c] * tx) * ty;
                        V[(y * w + x) * 3 + c] = target + (pc[c] - lp) + 0.9 * (s - pc[c]) + a * rn * (0.5 + 0.5 * (pc[c] + 1) / (lp + 1));
                    }
                }
            // deep shadows clip at black: brought back to the lightness wanted
            for (int pass = 0; pass < 3; pass++)
            {
                double m = 0;
                for (int j = 0; j < w * h; j++)
                    m += 0.114 * Clip(V[j * 3]) + 0.587 * Clip(V[j * 3 + 1]) + 0.299 * Clip(V[j * 3 + 2]);
                double shift = target - m / (w * h);
                if (Math.Abs(shift) < 0.5) break;
                for (int j = 0; j < V.Length; j++) V[j] += shift;
            }
            var outp = new byte[w * h * 3];
            for (int j = 0; j < V.Length; j++) outp[j] = Byte(V[j]);
            var made = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, outp, w * 3);
            made.Freeze();
            return made;
        }

        // one chip: how far from its middle (in chips, 0 to about 0.9), how far (pixels, about) from its edge, and a number
        // of its own -1..1 (how deep it is)
        private static void Cell(double x, double y, double size, uint seed, out double depth, out double edge, out double t)
        {
            double gx = x / size, gy = y / size;
            int ix = (int)Math.Floor(gx), iy = (int)Math.Floor(gy);
            double d1 = double.MaxValue, d2 = double.MaxValue;
            int bi = 0, bj = 0;
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int i = ix + di, j = iy + dj;
                    double px = i + 0.5 + 0.45 * FillsSteeled.Noise(i, j, seed), py = j + 0.5 + 0.45 * FillsSteeled.Noise(i, j, seed ^ 0x7f4a7c15u);
                    double d = (gx - px) * (gx - px) + (gy - py) * (gy - py);
                    if (d < d1) { d2 = d1; d1 = d; bi = i; bj = j; }
                    else if (d < d2) d2 = d;
                }
            depth = Math.Sqrt(d1);
            t = FillsSteeled.Noise(bi, bj, seed ^ 0x3c6ef372u);
            edge = (Math.Sqrt(d2) - Math.Sqrt(d1)) * size * 0.5;
        }

        private static double Clip(double v) => v < 0 ? 0 : v > 255 ? 255 : v;
        private static byte Byte(double v) => (byte)(v < 0 ? 0 : v > 255 ? 255 : Math.Round(v));

        // how much the lightness of 32-bit BGR pixels varies (standard deviation, 0-255)
        private static double Spread(byte[] px)
        {
            double s = 0, s2 = 0; long n = px.Length / 4;
            for (int i = 0; i < px.Length; i += 4) { double l = 0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2]; s += l; s2 += l * l; }
            double m = s / n; return Math.Sqrt(Math.Max(0, s2 / n - m * m));
        }

        /// <summary>The average color strength (max - min channel, 0-255) of a picture (for checks).</summary>
        internal static double Chroma(BitmapSource src)
        {
            var px = FillsSteeled.Pixels(src, src.PixelWidth, src.PixelHeight);
            double s = 0;
            for (int i = 0; i < px.Length; i += 4) s += Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
            return s / (px.Length / 4);
        }
    }
}
