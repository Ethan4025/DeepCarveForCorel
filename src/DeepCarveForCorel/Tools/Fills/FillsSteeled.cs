using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Steeled picture of a granite (owner, 2026-12-10: "The sawn finish should be the steeled finish and the steeled
    /// finish should have a very fine texture to it that makes it a little brighter then the sawn"). Sawn now shows the
    /// granite's Frost.fil; the libraries have no Steeled picture, so DeepCarve makes one per granite from its own
    /// pictures: the Frost.fil (the frosted look in the granite's own color) a little brighter and a little flatter, with a
    /// trace of the polished crystals (Polish.fil) and a very fine even grain. A granite with only Polish.fil gets it from
    /// that, much lighter and flatter.
    /// <para>
    /// Made on first use into DeepCarve's own folder, Documents\DeepCarve\Granite Fills\Steeled\{gt|dc}\&lt;granite
    /// folder&gt;\Steeled.fil (gt: the Granite Textures, dc: the shop's own granites), with Steeled.txt beside it saying
    /// which pictures it was made from (their size and time): when one of them changes it is made again. Written to a
    /// temporary file and then moved into place, so a half-written picture is never used. Never written inside the
    /// read-only Granite Textures folder. If it cannot be made, Steeled shows the granite's Frost.fil (never an error) and
    /// the Shape Builder shows that picture a little brighter.
    /// </para>
    /// </summary>
    internal static class FillsSteeled
    {
        /// <summary>The made picture's file name (the only name served from the cache: SbGranites.FillFile).</summary>
        public const string FileName = "Steeled.fil";
        /// <summary>What it was made from, beside it.</summary>
        public const string StampName = "Steeled.txt";
        /// <summary>The cache's sub-folders for the Granite Textures and for the shop's own granites.</summary>
        public const string TexturesSub = "gt", OwnSub = "dc";
        // raise when the way the picture is made changes: every granite's picture is then made again
        private const int Version = 1;

        private static readonly object Gate = new object();
        // a picture that failed with these sources is not tried again this session (the fallback is used meanwhile)
        private static readonly Dictionary<string, string> Failed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Documents\DeepCarve\Granite Fills\Steeled (not created here).</summary>
        public static string Root => ToolPaths.OwnPath(Path.Combine("Granite Fills", "Steeled"));

        /// <summary>Where the Steeled picture of this granite is kept, or null (no usable folder name).</summary>
        public static string CachePath(Granite g) => g == null ? null : CachePath(Root, g.Own, Path.GetFileName((g.Folder ?? "").TrimEnd('\\', '/')));

        /// <summary>The cache file under <paramref name="root"/> for a granite folder name, or null for an unsafe name.</summary>
        internal static string CachePath(string root, bool own, string folder)
        {
            if (string.IsNullOrEmpty(root) || !SafeName(folder)) return null;
            return Path.Combine(root, own ? OwnSub : TexturesSub, folder, FileName);
        }

        /// <summary>A plain folder name: not empty, not . or .., no path or invalid characters.</summary>
        internal static bool SafeName(string name) =>
            !string.IsNullOrEmpty(name) && name != "." && name != ".." && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && name.IndexOf('/') < 0 && name.IndexOf('\\') < 0 && name.Trim().Length == name.Length;

        /// <summary>
        /// The granite key a made Steeled picture belongs to ("gt/AmericanBlack"), read from its place:
        /// ...\Granite Fills\Steeled\{gt|dc}\&lt;folder&gt;\Steeled.fil (also a drawing made on another PC); null for any other file.
        /// </summary>
        public static string KeyOf(string file)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(file)) return null;
                var f = file.Trim().Replace('/', '\\');
                if (!string.Equals(Path.GetFileName(f), FileName, StringComparison.OrdinalIgnoreCase)) return null;
                var folderDir = Path.GetDirectoryName(f);
                var subDir = Path.GetDirectoryName(folderDir ?? "");
                var steeledDir = Path.GetDirectoryName(subDir ?? "");
                var folder = Path.GetFileName(folderDir ?? "");
                var sub = Path.GetFileName(subDir ?? "");
                if (!SafeName(folder) || !string.Equals(Path.GetFileName(steeledDir ?? ""), "Steeled", StringComparison.OrdinalIgnoreCase)) return null;
                if (!string.Equals(Path.GetFileName(Path.GetDirectoryName(steeledDir ?? "") ?? ""), "Granite Fills", StringComparison.OrdinalIgnoreCase)) return null;
                if (string.Equals(sub, TexturesSub, StringComparison.OrdinalIgnoreCase)) return FillsLibrary.TexturesPrefix + folder;
                if (string.Equals(sub, OwnSub, StringComparison.OrdinalIgnoreCase)) return FillsLibrary.OwnPrefix + folder;
                return null;
            }
            catch { return null; }
        }

        /// <summary>True for a Steeled picture DeepCarve made (<see cref="KeyOf"/> knows its granite).</summary>
        public static bool IsMade(string file) => KeyOf(file) != null;

        /// <summary>True when the granite has a picture its Steeled one can be made from (Frost.fil or Polish.fil). No file written.</summary>
        public static bool CanMake(Granite g) => g != null && (Source(g, "Frost.fil") != null || Source(g, "Polish.fil") != null);

        /// <summary>
        /// True when the granite has the Frost.fil its Steeled picture is best made from (owner, 2026-12-10: SbGranites.Resolve
        /// takes such a granite of the same name before one with Polish.fil only). No file written.
        /// </summary>
        public static bool HasFrost(Granite g) => g != null && Source(g, "Frost.fil") != null;

        private static string Source(Granite g, string name)
        {
            try { var p = Path.Combine(g.Folder, name); return File.Exists(p) ? p : null; } catch { return null; }
        }

        /// <summary>
        /// The Steeled picture of a granite: the one made before when its sources have not changed, else made now. When it
        /// cannot be made: the granite's Frost.fil (Sawn's picture, the old Steeled), else null (no picture: the finish's
        /// shade). Never throws.
        /// </summary>
        public static string For(Granite g)
        {
            if (g == null) return null;
            string frost = Source(g, "Frost.fil"), polish = Source(g, "Polish.fil");
            if (frost == null && polish == null) return null;
            try
            {
                var target = CachePath(g);
                if (target == null || Inside(target, FillsLibrary.TexturesRoot)) return frost;   // never inside the read-only textures
                var stamp = Stamp(frost, polish);
                lock (Gate)
                {
                    if (File.Exists(target) && ReadStamp(target) == stamp) return target;
                    if (Failed.TryGetValue(target, out var bad) && bad == stamp) return frost;
                    try
                    {
                        Make(frost, polish, target, g.Key);
                        WriteStamp(target, stamp);
                        Log.Write("tools: Steeled picture made for " + g.Name);
                        return target;
                    }
                    catch (Exception ex)
                    {
                        Failed[target] = stamp;
                        Log.Write("tools: Steeled picture not made for " + g.Name + " (Frost.fil is used): " + ex.Message);
                        // an older picture made from other sources is still better than none
                        return File.Exists(target) ? target : frost;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("tools: Steeled picture not found for " + g.Name + ": " + ex.Message);
                return frost;
            }
        }

        private static bool Inside(string path, string folder)
        {
            try
            {
                if (string.IsNullOrEmpty(folder)) return false;
                var top = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
                return Path.GetFullPath(path).StartsWith(top, StringComparison.OrdinalIgnoreCase);
            }
            catch { return true; }   // can't tell: never write
        }

        // which pictures (size and time) and which way of making it
        internal static string Stamp(string frost, string polish)
        {
            string One(string p)
            {
                if (p == null) return "-";
                var fi = new FileInfo(p);
                return fi.Length + "@" + fi.LastWriteTimeUtc.Ticks.ToString("x");
            }
            return "v" + Version + "|frost " + One(frost) + "|polish " + One(polish);
        }

        private static string ReadStamp(string target)
        {
            try { var p = Path.Combine(Path.GetDirectoryName(target), StampName); return File.Exists(p) ? File.ReadAllText(p).Trim() : null; } catch { return null; }
        }

        private static void WriteStamp(string target, string stamp)
        {
            var p = Path.Combine(Path.GetDirectoryName(target), StampName);
            var tmp = p + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            File.WriteAllText(tmp, stamp);
            Swap(tmp, p);
        }

        /// <summary>
        /// Makes the Steeled picture from <paramref name="frost"/> and/or <paramref name="polish"/> (either may be null, not
        /// both) into <paramref name="target"/> (a JPEG, as the library's .fil pictures), through a temporary file moved into
        /// place. <paramref name="seed"/>: the grain's pattern (the granite key: the same picture every time).
        /// </summary>
        internal static void Make(string frost, string polish, string target, string seed)
        {
            var f = frost == null ? null : Load(frost);
            var p = polish == null ? null : Load(polish);
            var made = Render(f, p, seed);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            var tmp = target + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                var enc = new JpegBitmapEncoder { QualityLevel = 90 };
                enc.Frames.Add(BitmapFrame.Create(made));
                using (var fs = File.Create(tmp)) enc.Save(fs);
                Swap(tmp, target);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        private static void Swap(string tmp, string target)
        {
            if (File.Exists(target)) File.Replace(tmp, target, null, true);
            else File.Move(tmp, target);
        }

        /// <summary>A picture file read whole (closed after), as 32-bit BGR.</summary>
        internal static BitmapSource Load(string file)
        {
            BitmapSource frame;
            using (var fs = File.OpenRead(file))
            {
                var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                frame = dec.Frames[0];
            }
            var conv = new FormatConvertedBitmap(frame, PixelFormats.Bgr32, null, 0);
            conv.Freeze();
            return conv;
        }

        /// <summary>
        /// The Steeled picture from the Frost and Polish pictures (either may be null, not both), the size of the Frost one
        /// (so it tiles at the same size as Sawn), as 24-bit BGR:
        ///   the Frost picture, its contrast a little lower (0.85), lifted to a little brighter than it is on average (the
        ///   lift is 40% of what is left up to white, at least 10 and at most 22 levels of 255); a trace (22%) of the
        ///   polished crystals; a very fine even grain (about 3 pixels across, +-6 levels), the same on every repeat;
        ///   with only a Polish picture: that one, its contrast halved, lifted half way to white.
        /// </summary>
        internal static BitmapSource Render(BitmapSource frost, BitmapSource polish, string seed)
        {
            var b = frost ?? polish ?? throw new ArgumentException("no picture to make Steeled from");
            int w = b.PixelWidth, h = b.PixelHeight;
            if (w < 2 || h < 2 || (long)w * h > 40_000_000L) throw new InvalidOperationException("picture size " + w + " x " + h);
            var B = Pixels(b, w, h);
            var P = frost != null && polish != null ? Pixels(polish, w, h) : null;
            Means(B, out double bL, out var bC);
            double[] pC = null;
            if (P != null) Means(P, out _, out pC);
            bool fromFrost = frost != null;
            double k = fromFrost ? 0.85 : 0.5;
            double target = fromFrost ? bL + Math.Max(10, Math.Min(22, 0.4 * (255 - bL))) : bL + 0.5 * (255 - bL);
            double lift = target - bL;
            uint s0 = Fnv(seed ?? "");
            const double cell = 3, amp = 6, trace = 0.22;
            int nx = Math.Max(1, (int)Math.Round(w / cell)), ny = Math.Max(1, (int)Math.Round(h / cell));
            var outp = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
            {
                double gy = (double)y * ny / h;
                int j0 = (int)gy; double ty = Smooth(gy - j0);
                for (int x = 0; x < w; x++)
                {
                    double gx = (double)x * nx / w;
                    int i0 = (int)gx; double tx = Smooth(gx - i0);
                    double n00 = Noise(i0 % nx, j0 % ny, s0), n10 = Noise((i0 + 1) % nx, j0 % ny, s0);
                    double n01 = Noise(i0 % nx, (j0 + 1) % ny, s0), n11 = Noise((i0 + 1) % nx, (j0 + 1) % ny, s0);
                    double grain = amp * ((n00 * (1 - tx) + n10 * tx) * (1 - ty) + (n01 * (1 - tx) + n11 * tx) * ty);
                    int i = (y * w + x) * 4, o = (y * w + x) * 3;
                    for (int c = 0; c < 3; c++)
                    {
                        double v = bC[c] + (B[i + c] - bC[c]) * k + lift + grain;
                        if (P != null) v += (P[i + c] - pC[c]) * trace;
                        outp[o + c] = (byte)(v < 0 ? 0 : v > 255 ? 255 : Math.Round(v));
                    }
                }
            }
            double dpiX = b.DpiX > 1 ? b.DpiX : 96, dpiY = b.DpiY > 1 ? b.DpiY : 96;
            var made = BitmapSource.Create(w, h, dpiX, dpiY, PixelFormats.Bgr24, null, outp, w * 3);
            made.Freeze();
            return made;
        }

        // 32-bit BGR pixels of a picture at w x h (another size is scaled to it)
        private static byte[] Pixels(BitmapSource src, int w, int h)
        {
            BitmapSource s = src.Format == PixelFormats.Bgr32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0);
            if (s.PixelWidth != w || s.PixelHeight != h)
                s = new TransformedBitmap(s, new ScaleTransform((double)w / s.PixelWidth, (double)h / s.PixelHeight));
            if (s.Format != PixelFormats.Bgr32) s = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0);
            if (s.PixelWidth != w || s.PixelHeight != h) throw new InvalidOperationException("the pictures could not be brought to one size");
            var px = new byte[w * h * 4];
            s.CopyPixels(px, w * 4, 0);
            return px;
        }

        // the average lightness (Rec. 601) and the average of each channel (B, G, R) of 32-bit BGR pixels
        private static void Means(byte[] px, out double light, out double[] chan)
        {
            double b = 0, g = 0, r = 0; long n = px.Length / 4;
            for (int i = 0; i < px.Length; i += 4) { b += px[i]; g += px[i + 1]; r += px[i + 2]; }
            chan = new[] { b / n, g / n, r / n };
            light = 0.114 * chan[0] + 0.587 * chan[1] + 0.299 * chan[2];
        }

        /// <summary>The average lightness (0-255, Rec. 601) of a picture (for checks).</summary>
        internal static double MeanLight(BitmapSource src)
        {
            Means(Pixels(src, src.PixelWidth, src.PixelHeight), out double l, out _);
            return l;
        }

        private static double Smooth(double t) => t * t * (3 - 2 * t);

        // -1..1 from a grid point and the seed (the same every time)
        private static double Noise(int i, int j, uint seed)
        {
            unchecked
            {
                uint hsh = seed ^ ((uint)i * 0x8da6b343u) ^ ((uint)j * 0xd8163841u);
                hsh ^= hsh >> 13; hsh *= 0x5bd1e995u; hsh ^= hsh >> 15;
                return (hsh & 0xffff) / 32767.5 - 1;
            }
        }

        private static uint Fnv(string s)
        {
            unchecked
            {
                uint hsh = 2166136261;
                foreach (var ch in s) { hsh ^= ch; hsh *= 16777619; }
                return hsh;
            }
        }
    }
}
