using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeepCarve.Corel.ShapeBuilder;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Owner, 2026-12-10: the granite finish pictures (Sawn shows Frost.fil, Steeled a picture DeepCarve makes a little
    /// brighter, Rock Pitch the rock face photo Rough.fil on top pieces and the base strip Horizontal.fil / Vertical.fil on
    /// bases), checked without CorelDRAW (tools\check-build.ps1 runs it: 'FinishPicturesSelfTest' is in its list). Reads no
    /// settings; writes only in a folder of its own under %TEMP%, taken away after.
    /// </summary>
    internal static class FinishPicturesSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.Message); } }

            Try("which picture each finish takes", () =>
            {
                string F(GraniteFinish f, bool wide, bool b) => FillsFinish.FileName(f, wide, b);
                Check(F(GraniteFinish.Polish, true, false) == "Polish.fil" && F(GraniteFinish.Polish, false, true) == "Polish.fil", "Polished is not Polish.fil");
                Check(F(GraniteFinish.Rough, true, false) == "Frost.fil" && F(GraniteFinish.Rough, false, true) == "Frost.fil", "Sawn is not Frost.fil (the old Steeled picture)");
                Check(F(GraniteFinish.Pitched, true, false) == "Rough.fil" && F(GraniteFinish.Pitched, false, false) == "Rough.fil", "Rock Pitch on a top piece is not Rough.fil");
                Check(F(GraniteFinish.Pitched, true, true) == "Horizontal.fil" && F(GraniteFinish.Pitched, false, true) == "Vertical.fil", "Rock Pitch on a base is not Horizontal.fil / Vertical.fil");
                Check(F(GraniteFinish.Starburst, true, true) == "Starburst.fil", "Starburst is not Starburst.fil");
                Check(F(GraniteFinish.Frost, true, false) == "Frost.fil" && F(GraniteFinish.Dusted, true, false) == "Frost.fil", "Steeled / Dusted do not fall back to Frost.fil");
                Check(F(GraniteFinish.Lettering, true, false) == null && F(GraniteFinish.White, true, true) == null, "a plain finish has a picture");
                // read back from a shape's picture
                Check(FillsFinish.FromFileName(@"C:\x\GeorgiaGray\Rough.fil") == GraniteFinish.Pitched && FillsFinish.FromFileName("Frost.fil") == GraniteFinish.Rough
                      && FillsFinish.FromFileName(@"C:\x\Granite Fills\Steeled\gt\GeorgiaGray\Steeled.fil") == GraniteFinish.Frost
                      && FillsFinish.FromFileName("Horizontal.fil") == GraniteFinish.Pitched && FillsFinish.FromFileName("Vertical.fil") == GraniteFinish.Pitched
                      && FillsFinish.FromFileName("Polish.fil") == GraniteFinish.Polish && FillsFinish.FromFileName("Thumbnail.png") == null, "a picture is read back as the wrong finish");
                // a drawing filled before 2026-12-10 stays in step with its tag; a tag that does not go with its picture does not
                Check(FillsFinish.Fits(GraniteFinish.Rough, "Rough.fil") && FillsFinish.Fits(GraniteFinish.Frost, "Frost.fil") && FillsFinish.Fits(GraniteFinish.Dusted, "Frost.fil"),
                    "an older drawing's Sawn on Rough.fil or Steeled / Dusted on Frost.fil is taken as out of step");
                Check(FillsFinish.Fits(GraniteFinish.Rough, "Frost.fil") && FillsFinish.Fits(GraniteFinish.Pitched, "Rough.fil") && FillsFinish.Fits(GraniteFinish.Frost, "Steeled.fil")
                      && FillsFinish.Fits(GraniteFinish.Dusted, "Steeled.fil") && FillsFinish.Fits(GraniteFinish.Pitched, "Vertical.fil"), "a picture put on now is out of step with its tag");
                Check(!FillsFinish.Fits(GraniteFinish.Polish, "Frost.fil") && !FillsFinish.Fits(GraniteFinish.Frost, "Rough.fil") && !FillsFinish.Fits(GraniteFinish.Pitched, "Polish.fil")
                      && !FillsFinish.Fits(null, "Polish.fil") && !FillsFinish.Fits(GraniteFinish.Polish, "x.png"), "a tag is taken as in step with another finish's picture");
            });

            Try("bases and top pieces", () =>
            {
                foreach (var r in new[] { "base", "Base", "base1", "First base", "Second base", "base3", "Sub-base", "subbase", "sub base", "base margin" })
                    Check(FillsFinish.IsBaseRole(r), "\"" + r + "\" is not a base");
                foreach (var r in new[] { "tablet", "die", "slant", "flat", "cap", "wall", "door", "back", "shelf", "bench", "benchleg", "pedestal", "plinth", "vase", "", null })
                    Check(!FillsFinish.IsBaseRole(r), "\"" + r + "\" is taken for a base");
                Check(FillsFinish.IsBaseRole(SbDraw.PieceType("sub-base")) && FillsFinish.IsBaseRole(SbDraw.PieceType("base")) && !FillsFinish.IsBaseRole(SbDraw.PieceType("cap")),
                    "the Shape Builder's roles are not read as bases the same way");
                // one picture over the face: a top piece's rock photo keeps its own proportion, a base strip is stretched to the box
                var top = FillsFinish.StretchSize(GraniteFinish.Pitched, false, 1, 6, 24);
                var bas = FillsFinish.StretchSize(GraniteFinish.Pitched, true, 0.125, 6, 24);
                var star = FillsFinish.StretchSize(GraniteFinish.Starburst, false, 1, 6, 24);
                Check(Near(top.W, 24) && Near(top.H, 24) && Near(bas.W, 6) && Near(bas.H, 24) && Near(star.W, 6) && Near(star.H, 24),
                    "the size of a stretched picture: top " + top + ", base " + bas + ", starburst " + star);
                var wide = FillsFinish.StretchSize(GraniteFinish.Pitched, false, 0.5, 40, 6);
                Check(Near(wide.W, 40) && Near(wide.H, 20) && wide.W >= 40 && wide.H >= 6, "a wide picture does not cover a 40 x 6 face in its own proportion: " + wide);
            });

            Try("where the Steeled pictures are kept", () =>
            {
                var root = @"C:\Users\Shop\Documents\DeepCarve\Granite Fills\Steeled";
                Check(FillsSteeled.CachePath(root, false, "AmericanBlack") == root + @"\gt\AmericanBlack\Steeled.fil"
                      && FillsSteeled.CachePath(root, true, "Bahama Blue") == root + @"\dc\Bahama Blue\Steeled.fil", "the cache place of a granite");
                foreach (var bad in new[] { "", null, ".", "..", @"a\b", "a/b", @"..\..\x", "a:b", " lead", "trail " })
                    Check(FillsSteeled.CachePath(root, false, bad) == null, "an unsafe folder name is taken into the cache: \"" + bad + "\"");
                Check(FillsSteeled.KeyOf(root + @"\gt\AmericanBlack\Steeled.fil") == "gt/AmericanBlack" && FillsSteeled.KeyOf(root + @"\dc\Bahama Blue\Steeled.fil") == "dc/Bahama Blue"
                      && FillsSteeled.KeyOf(@"D:\Other PC\DeepCarve\Granite Fills\Steeled\gt\JetBlack\Steeled.fil") == "gt/JetBlack", "a made Steeled picture does not name its granite");
                Check(FillsSteeled.KeyOf(root + @"\gt\AmericanBlack\Polish.fil") == null && FillsSteeled.KeyOf(root + @"\xx\AmericanBlack\Steeled.fil") == null
                      && FillsSteeled.KeyOf(@"C:\Granite Textures\AmericanBlack\Steeled.fil") == null && FillsSteeled.KeyOf(@"C:\x\Steeled\gt\AmericanBlack\Steeled.fil") == null
                      && FillsSteeled.KeyOf(null) == null && FillsSteeled.KeyOf(root + @"\gt\..\Steeled.fil") == null, "a file that is no made Steeled picture names a granite");
            });

            Try("serving the pictures to the Shape Builder", () =>
            {
                var tmp = Path.Combine(Path.GetTempPath(), "deepcarve-finish-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    string own = Path.Combine(tmp, "Fills"), tex = Path.Combine(tmp, "Granite Textures"), steel = Path.Combine(tmp, "Steeled");
                    foreach (var d in new[] { Path.Combine(own, "Mine"), Path.Combine(tex, "GeorgiaGray"), Path.Combine(steel, "gt", "GeorgiaGray"), Path.Combine(steel, "dc", "Mine") }) Directory.CreateDirectory(d);
                    foreach (var f in new[] { Path.Combine(tex, "GeorgiaGray", "Rough.fil"), Path.Combine(tex, "GeorgiaGray", "Steeled.fil"), Path.Combine(steel, "gt", "GeorgiaGray", "Steeled.fil"),
                                              Path.Combine(steel, "gt", "GeorgiaGray", "Steeled.txt"), Path.Combine(steel, "gt", "GeorgiaGray", "Polish.fil"), Path.Combine(steel, "dc", "Mine", "Steeled.fil") })
                        File.WriteAllText(f, "x");
                    string Serve(string rest, string sr = "-") => SbGranites.FillFile(SbGranites.FillsPrefix + rest, own, tex, sr == "-" ? steel : sr);
                    Check(Serve("steeled-textures/GeorgiaGray/Steeled.fil?v=1") == Path.Combine(steel, "gt", "GeorgiaGray", "Steeled.fil")
                          && Serve("steeled-dc/Mine/Steeled.fil") == Path.Combine(steel, "dc", "Mine", "Steeled.fil"), "a made Steeled picture is not served");
                    Check(Serve("textures/GeorgiaGray/Rough.fil") == Path.Combine(tex, "GeorgiaGray", "Rough.fil"), "a library picture is no longer served");
                    Check(Serve("steeled-textures/GeorgiaGray/Steeled.txt") == null && Serve("steeled-textures/GeorgiaGray/Polish.fil") == null
                          && Serve("steeled-textures/%2e%2e/Steeled.fil") == null && Serve("steeled-textures/..%5Cdc%5CMine/Steeled.fil") == null
                          && Serve("steeled-textures/GeorgiaGray/..%2F..%2FFills/Steeled.fil") == null && Serve("steeled-textures/Nope/Steeled.fil") == null
                          && Serve("steeled-gt/GeorgiaGray/Steeled.fil") == null && Serve("steeled-textures/GeorgiaGray/Steeled.fil", null) == null
                          && Serve("steeled-textures/x/GeorgiaGray/Steeled.fil") == null, "something other than a made Steeled picture is served from the cache");
                    Check(Serve("textures/GeorgiaGray/Steeled.fil") == null, "a Steeled.fil inside a granite folder is served as if DeepCarve had made it");
                    // the three-root form (an older caller) never serves the cache
                    Check(SbGranites.FillFile(SbGranites.FillsPrefix + "steeled-textures/GeorgiaGray/Steeled.fil", own, tex) == null, "the cache is served without being asked for");
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            });

            Try("which granite gives the Steeled picture", () =>
            {
                // owner, 2026-12-10: a Gemstone granite has Polish.fil only; Steeled comes from the Frost.fil of the Granite
                // Textures granite of the same name (or its twin), as Sawn does, and from Polish.fil only when none has one
                var tmp = Path.Combine(Path.GetTempPath(), "deepcarve-finish-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Granite G(bool own, string folder, string name, params string[] files)
                    {
                        var dir = Path.Combine(tmp, own ? "Fills" : "Granite Textures", folder);
                        Directory.CreateDirectory(dir);
                        foreach (var f in files) File.WriteAllText(Path.Combine(dir, f), "x");
                        return new Granite { Key = (own ? "dc/" : "gt/") + folder, Folder = dir, Name = name, Own = own, Size = 12 };
                    }
                    var gemJet = G(true, "JetBlack", "Jet Black", SbGranites.Mark, "Polish.fil");
                    var texJet = G(false, "JetBlack", "Jet Black", "Polish.fil", "Frost.fil", "Rough.fil");
                    var gemGeo = G(true, "GeorgiaGrey", "Georgia Grey", SbGranites.Mark, "Polish.fil");
                    var texGeo = G(false, "GeorgiaGray", "Georgia Gray", "Polish.fil", "Frost.fil");
                    var lone = G(true, "OnlyMine", "Only Mine", SbGranites.Mark, "Polish.fil");
                    var all = new List<Granite> { gemJet, texJet, gemGeo, texGeo, lone };
                    Granite Find(string k) => all.FirstOrDefault(x => string.Equals(x.Key, k, StringComparison.OrdinalIgnoreCase));
                    Granite R(string k, GraniteFinish f, out Granite owner) => SbGranites.Resolve(k, f, out _, out owner, null, all, Find);
                    Check(R("dc/JetBlack", GraniteFinish.Frost, out var o1) == texJet && o1 == texJet, "Steeled of a Gemstone granite is not made from the Frost.fil of the same name");
                    Check(R("dc/JetBlack", GraniteFinish.Dusted, out _) == texJet, "Dusted of a Gemstone granite is not made from the Frost.fil of the same name");
                    Check(R("dc/JetBlack", GraniteFinish.Rough, out _) == texJet, "Sawn of a Gemstone granite is not the Frost.fil of the same name");
                    Check(R("Jet Black", GraniteFinish.Frost, out _) == texJet, "Steeled by name does not come from the Frost.fil");
                    Check(R("dc/JetBlack", GraniteFinish.Polish, out var o2) == gemJet && o2 == gemJet, "Polished is no longer the Gemstone photo");
                    Check(R("dc/GeorgiaGrey", GraniteFinish.Frost, out var o3) == texGeo && o3 == gemGeo, "Steeled does not come from a twin's Frost.fil (the piece keeps its granite)");
                    Check(R("dc/OnlyMine", GraniteFinish.Frost, out var o4) == lone && o4 == lone, "a granite with Polish.fil only and no other of its name gets no Steeled picture");
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            });

            Try("making the Steeled picture", () =>
            {
                // a light frosted gray and a darker polished red, as the libraries' pictures are
                var frost = Picture(240, 200, (x, y, n) => (190 + n * 18, 186 + n * 18, 184 + n * 18));
                var polish = Picture(240, 200, (x, y, n) => (130 + n * 30, 95 + n * 25, 85 + n * 25));
                var made = FillsSteeled.Render(frost, polish, "gt/Test");
                double mf = FillsSteeled.MeanLight(frost), ms = FillsSteeled.MeanLight(made);
                Check(made.PixelWidth == 240 && made.PixelHeight == 200, "the Steeled picture is not the size of the Frost picture (" + made.PixelWidth + " x " + made.PixelHeight + ")");
                Check(ms > mf - 30 && ms <= Math.Max(Math.Min(mf + 9, 211), 205), "the Steeled picture is not about as light as Sawn (owner, 2026-12-11: not white): " + Math.Round(mf) + " -> " + Math.Round(ms));
                Check(FillsSteeled.Spread(made) > FillsSteeled.Spread(frost) + 4, "the Steeled picture shows no more texture than Sawn: " + Math.Round(FillsSteeled.Spread(frost)) + " -> " + Math.Round(FillsSteeled.Spread(made)));
                var again = FillsSteeled.Render(frost, polish, "gt/Test");
                Check(Same(made, again), "the Steeled picture is not the same every time it is made");
                var dark = FillsSteeled.Render(null, Picture(64, 64, (x, y, n) => (12 + n * 8, 12 + n * 8, 12 + n * 8)), "gt/Black");
                Check(FillsSteeled.MeanLight(dark) > 100, "a Steeled made from a black Polish picture only is not light: " + Math.Round(FillsSteeled.MeanLight(dark)));
                // into a file through a temporary one, and read back as a picture
                var tmp = Path.Combine(Path.GetTempPath(), "deepcarve-finish-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Directory.CreateDirectory(tmp);
                    string fFile = Path.Combine(tmp, "Frost.fil"), pFile = Path.Combine(tmp, "Polish.fil"), target = Path.Combine(tmp, "out", "gt", "Test", "Steeled.fil");
                    Jpeg(frost, fFile); Jpeg(polish, pFile);
                    FillsSteeled.Make(fFile, pFile, target, "gt/Test");
                    var back = FillsSteeled.Load(target);
                    Check(back.PixelWidth == 240 && back.PixelHeight == 200 && FillsSteeled.Spread(back) > FillsSteeled.Spread(FillsSteeled.Load(fFile)) + 4,
                        "the Steeled file is not a picture with more texture than Sawn");
                    Check(Directory.GetFiles(Path.GetDirectoryName(target)).Length == 1, "a temporary file is left beside the Steeled picture");
                    FillsSteeled.Make(fFile, pFile, target, "gt/Test");   // made again over the old one
                    Check(File.Exists(target) && Directory.GetFiles(Path.GetDirectoryName(target)).Length == 1, "the Steeled picture is not replaced in place");
                    var s1 = FillsSteeled.Stamp(fFile, pFile);
                    File.SetLastWriteTimeUtc(fFile, DateTime.UtcNow.AddMinutes(5));
                    Check(s1 != FillsSteeled.Stamp(fFile, pFile) && FillsSteeled.Stamp(fFile, null) != s1, "a changed Frost picture does not make the Steeled one again");
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            });

            return fails;
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;

        // a picture w x h whose color at x, y comes from f (n: an even noise -1..1 at about 3 pixels)
        private static BitmapSource Picture(int w, int h, Func<int, int, double, (double R, double G, double B)> f)
        {
            var px = new byte[w * h * 3];
            var rnd = new Random(7);
            var grid = new double[w / 3 + 2, h / 3 + 2];
            for (int i = 0; i < grid.GetLength(0); i++) for (int j = 0; j < grid.GetLength(1); j++) grid[i, j] = rnd.NextDouble() * 2 - 1;
            byte B(double v) => (byte)Math.Max(0, Math.Min(255, Math.Round(v)));
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var (r, g, b) = f(x, y, grid[x / 3, y / 3]);
                    int o = (y * w + x) * 3;
                    px[o] = B(b); px[o + 1] = B(g); px[o + 2] = B(r);
                }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, px, w * 3);
            bmp.Freeze();
            return bmp;
        }

        private static bool Same(BitmapSource a, BitmapSource b)
        {
            int stride = a.PixelWidth * 3;
            var pa = new byte[stride * a.PixelHeight]; var pb = new byte[stride * b.PixelHeight];
            a.CopyPixels(pa, stride, 0); b.CopyPixels(pb, stride, 0);
            if (pa.Length != pb.Length) return false;
            for (int i = 0; i < pa.Length; i++) if (pa[i] != pb[i]) return false;
            return true;
        }

        private static void Jpeg(BitmapSource src, string file)
        {
            var enc = new JpegBitmapEncoder { QualityLevel = 95 };
            enc.Frames.Add(BitmapFrame.Create(src));
            using (var fs = File.Create(file)) enc.Save(fs);
        }
    }
}
