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

            // owner, 2026-12-12: "It is now installed on another computer, however it does not have the rock pitch or sawn
            // finishes, it is showing the shape and texture but not the color": a granite with no real Sawn or Rock Pitch
            // picture gets one DeepCarve makes from its Polish.fil (FillsMade)
            Try("the made Sawn and Rock Pitch pictures are read back", () =>
            {
                var root = @"C:\Users\Shop\Documents\DeepCarve\Granite Fills\Made";
                Check(FillsMade.CachePath(root, false, "JetBlack", MadeKind.Sawn) == root + @"\gt\JetBlack\Sawn.fil"
                      && FillsMade.CachePath(root, true, "Jet Black", MadeKind.RockAcross) == root + @"\dc\Jet Black\RockAcross.fil", "the cache place of a made picture");
                foreach (var bad in new[] { "", null, "..", @"a\b", "a/b" })
                    Check(FillsMade.CachePath(root, false, bad, MadeKind.Rock) == null, "an unsafe folder name is taken into the made cache: \"" + bad + "\"");
                Check(FillsMade.KeyOf(root + @"\gt\JetBlack\Sawn.fil") == "gt/JetBlack" && FillsMade.KeyOf(root + @"\dc\Mine\Rock.fil") == "dc/Mine"
                      && FillsMade.KeyOf(@"D:\Other PC\DeepCarve\Granite Fills\Made\gt\JetBlack\RockDown.fil") == "gt/JetBlack", "a made picture does not name its granite");
                Check(FillsMade.KeyOf(root + @"\gt\JetBlack\Sawn.txt") == null && FillsMade.KeyOf(root + @"\gt\JetBlack\Polish.fil") == null
                      && FillsMade.KeyOf(@"C:\Granite Textures\JetBlack\Sawn.fil") == null && FillsMade.KeyOf(@"C:\x\Made\gt\JetBlack\Sawn.fil") == null
                      && FillsMade.KeyOf(root + @"\xx\JetBlack\Rock.fil") == null && FillsMade.KeyOf(null) == null, "a file that is no made picture names a granite");
                Check(FillsFinish.FromFileName(root + @"\gt\JetBlack\Sawn.fil") == GraniteFinish.Rough && FillsFinish.FromFileName("Rock.fil") == GraniteFinish.Pitched
                      && FillsFinish.FromFileName("RockAcross.fil") == GraniteFinish.Pitched && FillsFinish.FromFileName("RockDown.fil") == GraniteFinish.Pitched,
                    "a made picture is read back as the wrong finish");
                Check(FillsFinish.Fits(GraniteFinish.Rough, "Sawn.fil") && FillsFinish.Fits(GraniteFinish.Pitched, "Rock.fil") && FillsFinish.Fits(GraniteFinish.Pitched, "RockDown.fil")
                      && !FillsFinish.Fits(GraniteFinish.Polish, "Sawn.fil") && !FillsFinish.Fits(GraniteFinish.Rough, "Rock.fil"), "a tag is out of step with a made picture (or in step with the wrong one)");
                Check(FillsMade.KindFor(GraniteFinish.Rough, true, true) == MadeKind.Sawn && FillsMade.KindFor(GraniteFinish.Pitched, true, false) == MadeKind.Rock
                      && FillsMade.KindFor(GraniteFinish.Pitched, true, true) == MadeKind.RockAcross && FillsMade.KindFor(GraniteFinish.Pitched, false, true) == MadeKind.RockDown
                      && FillsMade.KindFor(GraniteFinish.Polish, true, false) == null && FillsMade.KindFor(GraniteFinish.Frost, true, false) == null
                      && FillsMade.KindFor(GraniteFinish.Starburst, true, false) == null, "the wrong made picture for a finish");
            });

            Try("making the Sawn and Rock Pitch pictures", () =>
            {
                // a mid gray, a dark red and a light pink-gray (as Georgia Grey, Coral Pink: polished lightness about 155)
                // polished granite with crystals
                foreach (var polish in new[] { Picture(240, 200, (x, y, n) => (100 + n * 30, 98 + n * 30, 95 + n * 30)), Picture(160, 160, (x, y, n) => (90 + n * 25, 40 + n * 20, 35 + n * 20)),
                                               Picture(256, 256, (x, y, n) => (172 + n * 30, 150 + n * 30, 145 + n * 30)) })
                {
                    var sawn = FillsMade.Render(polish, MadeKind.Sawn, "dc/Test");
                    var steeled = FillsSteeled.Render(sawn, polish, "dc/Test");
                    double lp = FillsSteeled.MeanLight(polish), ls = FillsSteeled.MeanLight(sawn), lst = FillsSteeled.MeanLight(steeled);
                    Check(Math.Max(sawn.PixelWidth, sawn.PixelHeight) == FillsMade.TexturesWidth && Math.Abs((double)sawn.PixelHeight / sawn.PixelWidth - (double)polish.PixelHeight / polish.PixelWidth) < 0.01,
                        "the made Sawn is not the Polish picture's proportions at the Granite Textures' size (it would tile at another size, or its grain be coarse): "
                        + polish.PixelWidth + " x " + polish.PixelHeight + " -> " + sawn.PixelWidth + " x " + sawn.PixelHeight);
                    Check(steeled.PixelWidth == sawn.PixelWidth && steeled.PixelHeight == sawn.PixelHeight, "the Steeled made from the made Sawn is not its size");
                    Check(ls > lp + 40, "the made Sawn is not much lighter than polished: " + Math.Round(lp) + " -> " + Math.Round(ls));
                    Check(lst > ls + 5, "the made Sawn is not darker than Steeled (owner: Steeled \"a little brighter then the sawn\"): Sawn " + Math.Round(ls) + ", Steeled " + Math.Round(lst));
                    Check(FillsSteeled.Spread(sawn) < 32 && FillsMade.Chroma(sawn) < FillsMade.Chroma(polish) && FillsMade.Chroma(sawn) > FillsMade.Chroma(polish) * 0.3,
                        "the made Sawn is not a soft matte picture in the granite's color: spread " + Math.Round(FillsSteeled.Spread(sawn)) + ", color " + Math.Round(FillsMade.Chroma(polish)) + " -> " + Math.Round(FillsMade.Chroma(sawn)));
                    var rock = FillsMade.Render(polish, MadeKind.Rock, "dc/Test");
                    double lr = FillsSteeled.MeanLight(rock);
                    Check(rock.PixelWidth == rock.PixelHeight && rock.PixelWidth >= 512, "the made rock face is not square (it covers the face in its own proportion)");
                    Check(lr > lp + 3 && lr < ls, "the made Rock Pitch is not lighter than polished and darker than Sawn: " + Math.Round(lp) + " -> " + Math.Round(lr));
                    Check(FillsSteeled.Spread(rock) > FillsSteeled.Spread(polish) + 15, "the made Rock Pitch shows no rough relief: " + Math.Round(FillsSteeled.Spread(polish)) + " -> " + Math.Round(FillsSteeled.Spread(rock)));
                    Check(FillsMade.Chroma(rock) > FillsMade.Chroma(polish) * 0.7, "the made Rock Pitch lost the granite's color");
                    var across = FillsMade.Render(polish, MadeKind.RockAcross, "dc/Test");
                    var downP = FillsMade.Render(polish, MadeKind.RockDown, "dc/Test");
                    Check(across.PixelWidth > across.PixelHeight * 4 && downP.PixelHeight > downP.PixelWidth * 3, "the made base strips are not long strips (as Horizontal.fil / Vertical.fil)");
                    // as the real Horizontal.fil: lighter than polished on a dark or mid granite, a little darker on a light one
                    Check(Math.Abs(FillsSteeled.MeanLight(across) - (58 + 0.6 * lp)) < 8 && FillsSteeled.Spread(across) > FillsSteeled.Spread(polish),
                        "the made base strip is not at the real strips' lightness (58 + 0.6 x polished) and rougher than polished: " + Math.Round(lp) + " -> " + Math.Round(FillsSteeled.MeanLight(across)));
                    Check(Same(sawn, FillsMade.Render(polish, MadeKind.Sawn, "dc/Test")) && Same(rock, FillsMade.Render(polish, MadeKind.Rock, "dc/Test")),
                        "a made picture is not the same every time");
                    Check(!Same(rock, FillsMade.Render(polish, MadeKind.Rock, "dc/Other")), "two granites' rock faces are alike (the seed is not the granite)");
                }
                // owner, 2026-12-12: the shop's Gemstone Polish.fil is 256 pixels for a tile the Granite Textures' pictures give
                // 1152: the made Sawn's grain is as fine on the stone from either (it came out 4.5 times coarser from 256)
                foreach (int size in new[] { 256, 1152 })
                {
                    var flat = Picture(size, size, (x, y, n) => (120 + n, 118 + n, 116 + n));
                    var fine = FillsMade.Render(flat, MadeKind.Sawn, "dc/Grain");
                    double coarse = Coarse(fine);
                    Check(fine.PixelWidth == FillsMade.TexturesWidth && coarse < 0.45,
                        "the made Sawn's grain from a " + size + "-pixel Polish picture is not fine on the stone: " + fine.PixelWidth + " pixels, " + Math.Round(coarse, 2) + " of it left in 1/128 of a tile");
                }
                // a black granite still gets a light gray Sawn and a dark rock face, as the real ones
                var black = Picture(64, 64, (x, y, n) => (8 + n * 6, 8 + n * 6, 8 + n * 6));
                double lb = FillsSteeled.MeanLight(FillsMade.Render(black, MadeKind.Sawn, "dc/Black")), lrb = FillsSteeled.MeanLight(FillsMade.Render(black, MadeKind.Rock, "dc/Black"));
                Check(lb > 150 && lb < 190 && lrb > 20 && lrb < 60, "a black granite's made Sawn / Rock Pitch: " + Math.Round(lb) + " / " + Math.Round(lrb));
            });

            Try("which granite gives the Sawn and Rock Pitch pictures", () =>
            {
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
                    var texGeo = G(false, "GeorgiaGray", "Georgia Gray", "Polish.fil", "Frost.fil", "Rough.fil", "Horizontal.fil", "Vertical.fil");
                    var lone = G(true, "OnlyMine", "Only Mine", SbGranites.Mark, "Polish.fil");
                    var bare = G(true, "NoPictures", "No Pictures", SbGranites.Mark);
                    var all = new List<Granite> { gemJet, texJet, gemGeo, texGeo, lone, bare };
                    Granite Find(string k) => all.FirstOrDefault(x => string.Equals(x.Key, k, StringComparison.OrdinalIgnoreCase));
                    Granite R(string k, GraniteFinish f, bool? b, out Granite owner) => SbGranites.Resolve(k, f, out _, out owner, b, all, Find);
                    // real pictures first: the granite's own, one of the same name, a twin
                    Check(R("dc/JetBlack", GraniteFinish.Rough, null, out _) == texJet && R("dc/JetBlack", GraniteFinish.Pitched, false, out _) == texJet,
                        "Sawn / Rock Pitch of a Gemstone granite is not the real picture of the same name (a made one was taken first)");
                    Check(R("dc/GeorgiaGrey", GraniteFinish.Pitched, true, out var oGeo) == texGeo && oGeo == gemGeo && R("dc/GeorgiaGrey", GraniteFinish.Rough, null, out _) == texGeo,
                        "Sawn / Rock Pitch does not come from a twin's real picture before a made one");
                    // no real picture anywhere: the granite itself, with the picture made from its Polish.fil
                    Check(R("dc/OnlyMine", GraniteFinish.Rough, null, out var oL) == lone && oL == lone && R("dc/OnlyMine", GraniteFinish.Pitched, false, out _) == lone
                          && R("dc/OnlyMine", GraniteFinish.Pitched, true, out _) == lone, "a Polish-only granite does not resolve Sawn / Rock Pitch to itself");
                    // Jet Black's real granites have no base strip: a base takes the Gemstone granite's made strip
                    Check(R("dc/JetBlack", GraniteFinish.Pitched, true, out var oJ) == gemJet && oJ == gemJet, "a base with no real strip anywhere does not take the made one");
                    Check(lone.Has(GraniteFinish.Rough, true) && lone.Has(GraniteFinish.Pitched, true, true) && !lone.HasReal(GraniteFinish.Rough, true) && !lone.HasReal(GraniteFinish.Pitched, true)
                          && !bare.Has(GraniteFinish.Rough, true) && !bare.Has(GraniteFinish.Pitched, false), "which granites have (or can make) a Sawn / Rock Pitch picture");
                    Check(!lone.Missing().Any(m => m == "Sawn" || m.StartsWith("Rock Pitch") || m == "Steeled"), "a Polish-only granite is listed as missing Sawn, Rock Pitch or Steeled: " + string.Join(", ", lone.Missing()));
                    // a granite with the real pictures uses them (nothing is made for it)
                    Check(texGeo.File(GraniteFinish.Rough, true) == Path.Combine(texGeo.Folder, "Frost.fil") && texGeo.File(GraniteFinish.Pitched, true) == Path.Combine(texGeo.Folder, "Rough.fil")
                          && texGeo.File(GraniteFinish.Pitched, true, true) == Path.Combine(texGeo.Folder, "Horizontal.fil")
                          && FillsGranite.PictureFor(texGeo, GraniteFinish.Pitched, 6, 30, true) == Path.Combine(texGeo.Folder, "Vertical.fil"), "a granite with real pictures does not use them");
                    // made pictures into a cache of the test's own, with their addresses
                    var madeRoot = Path.Combine(tmp, "Made");
                    Jpeg(Picture(96, 96, (x, y, n) => (90 + n * 25, 40 + n * 20, 35 + n * 20)), Path.Combine(lone.Folder, "Polish.fil"));
                    var sawnFile = FillsMade.For(lone, MadeKind.Sawn, madeRoot, Path.Combine(tmp, "Granite Textures"));
                    var rockFile = FillsMade.For(lone, MadeKind.Rock, madeRoot, Path.Combine(tmp, "Granite Textures"));
                    Check(sawnFile == Path.Combine(madeRoot, "dc", "OnlyMine", "Sawn.fil") && File.Exists(sawnFile) && rockFile == Path.Combine(madeRoot, "dc", "OnlyMine", "Rock.fil") && File.Exists(rockFile),
                        "the made pictures are not in the cache: " + sawnFile + " / " + rockFile);
                    var realMade = Path.Combine(tmp, "Granite Fills", "Made", "dc", "OnlyMine", "Rock.fil");
                    Check((SbGranites.FillUrl(lone, realMade) ?? "").StartsWith(SbGranites.FillsPrefix + "made-dc/OnlyMine/Rock.fil", StringComparison.Ordinal)
                          && (SbGranites.FillUrl(texJet, Path.Combine(tmp, "Granite Fills", "Made", "gt", "JetBlack", "Sawn.fil")) ?? "").StartsWith(SbGranites.FillsPrefix + "made-textures/JetBlack/Sawn.fil", StringComparison.Ordinal),
                        "a made picture's address is not under made-dc / made-textures");
                    // made once, then kept; made again when the Polish.fil or the recipe changes
                    var t1 = File.GetLastWriteTimeUtc(sawnFile);
                    System.Threading.Thread.Sleep(30);
                    Check(FillsMade.For(lone, MadeKind.Sawn, madeRoot, null) == sawnFile && File.GetLastWriteTimeUtc(sawnFile) == t1, "a made picture is made again though nothing changed");
                    File.SetLastWriteTimeUtc(Path.Combine(lone.Folder, "Polish.fil"), DateTime.UtcNow.AddMinutes(5));
                    FillsMade.For(lone, MadeKind.Sawn, madeRoot, null);
                    var t2 = File.GetLastWriteTimeUtc(sawnFile);
                    Check(t2 != t1, "a changed Polish.fil does not make the Sawn picture again");
                    var stampFile = Path.ChangeExtension(sawnFile, ".txt");
                    Check(File.ReadAllText(stampFile).StartsWith("v" + FillsMade.Version + "|Sawn|", StringComparison.Ordinal), "the made picture's stamp has no recipe version");
                    File.WriteAllText(stampFile, File.ReadAllText(stampFile).Replace("v" + FillsMade.Version + "|", "v0|"));   // made by an older recipe
                    System.Threading.Thread.Sleep(30);
                    FillsMade.For(lone, MadeKind.Sawn, madeRoot, null);
                    Check(File.GetLastWriteTimeUtc(sawnFile) != t2 && File.ReadAllText(stampFile).StartsWith("v" + FillsMade.Version + "|"), "a picture made by an older recipe is not made again");
                    Check(Directory.GetFiles(Path.GetDirectoryName(sawnFile)).All(f => f.EndsWith(".fil") || f.EndsWith(".txt")), "a temporary file is left in the made cache");
                    // never into the read-only textures or the granite's own folder; nothing without a Polish.fil
                    Check(FillsMade.For(lone, MadeKind.Sawn, tmp, tmp) == null && FillsMade.For(lone, MadeKind.Rock, Path.Combine(lone.Folder, "x"), null) == null
                          && FillsMade.For(bare, MadeKind.Sawn, madeRoot, null) == null, "a made picture is written inside the textures or a granite folder, or made without a Polish.fil");
                    // served by their exact names only, from the made cache only
                    Directory.CreateDirectory(Path.Combine(madeRoot, "gt", "JetBlack"));
                    File.WriteAllText(Path.Combine(madeRoot, "gt", "JetBlack", "Sawn.fil"), "x");
                    File.WriteAllText(Path.Combine(texJet.Folder, "Sawn.fil"), "x");
                    string own = Path.Combine(tmp, "Fills"), tex = Path.Combine(tmp, "Granite Textures"), steel = Path.Combine(tmp, "Steeled");
                    string Serve(string rest, string mr = "-") => SbGranites.FillFile(SbGranites.FillsPrefix + rest, own, tex, steel, mr == "-" ? madeRoot : mr);
                    Check(Serve("made-dc/OnlyMine/Sawn.fil?v=1") == sawnFile && Serve("made-dc/OnlyMine/Rock.fil") == rockFile
                          && Serve("made-textures/JetBlack/Sawn.fil") == Path.Combine(madeRoot, "gt", "JetBlack", "Sawn.fil"), "a made picture is not served");
                    Check(Serve("made-dc/OnlyMine/Sawn.txt") == null && Serve("made-dc/OnlyMine/Polish.fil") == null && Serve("made-dc/OnlyMine/Steeled.fil") == null
                          && Serve("made-dc/%2e%2e/Sawn.fil") == null && Serve("made-dc/OnlyMine/..%5C..%5CFills/Sawn.fil") == null && Serve("made-dc/Nope/Sawn.fil") == null
                          && Serve("made-dc/OnlyMine/Sawn.fil", null) == null && Serve("made-gt/JetBlack/Sawn.fil") == null && Serve("made-dc/x/OnlyMine/Sawn.fil") == null,
                        "something other than a made picture is served from the made cache");
                    Check(Serve("textures/JetBlack/Sawn.fil") == null && Serve("steeled-textures/JetBlack/Sawn.fil") == null, "a Sawn.fil outside the made cache is served as if DeepCarve had made it");
                    Check(Serve("textures/JetBlack/Rough.fil") == Path.Combine(texJet.Folder, "Rough.fil"), "a real picture is no longer served");
                    Check(SbGranites.FillFile(SbGranites.FillsPrefix + "made-dc/OnlyMine/Sawn.fil", own, tex, steel) == null, "the made cache is served without being asked for");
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

        // how much of a picture's lightness spread is left when it is averaged over squares 1/128 of its width (9 pixels of a
        // 1152-pixel tile): near 1 for a coarse grain (clouds), low for a fine one
        private static double Coarse(BitmapSource src)
        {
            int w = src.PixelWidth, h = src.PixelHeight, b = Math.Max(1, w / 128);
            var px = FillsSteeled.Pixels(src, w, h);
            double L(int x, int y) { int i = (y * w + x) * 4; return 0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2]; }
            double s = 0, s2 = 0, m = 0, m2 = 0; int n = 0, nb = 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { double l = L(x, y); s += l; s2 += l * l; n++; }
            for (int by = 0; by + b <= h; by += b)
                for (int bx = 0; bx + b <= w; bx += b)
                {
                    double a = 0;
                    for (int y = by; y < by + b; y++) for (int x = bx; x < bx + b; x++) a += L(x, y);
                    a /= b * b; m += a; m2 += a * a; nb++;
                }
            double sd = Math.Sqrt(Math.Max(1e-9, s2 / n - (s / n) * (s / n))), sdb = Math.Sqrt(Math.Max(0, m2 / nb - (m / nb) * (m / nb)));
            return sdb / sd;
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
