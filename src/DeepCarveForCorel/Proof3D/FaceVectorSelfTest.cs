using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DeepCarve.Corel.Proof3D;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;
using El = DeepCarve.Corel.Proof3D.FaceVectorPure.El;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The face designs read as vectors (FaceVectorPure), without CorelDRAW (tools\check-build.ps1 runs it: 'FaceVectorSelfTest'
    /// is in its list): the path data read back by SbPath, the unit factor, the colours, the cut classes of typical shapes,
    /// the budget and the answer's keys and hash.
    /// </summary>
    internal static class FaceVectorSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.Message); } }
            bool Near(double a, double b, double tol = 1e-3) => Math.Abs(a - b) <= tol;
            const byte S = FaceVectorPure.Start, L = FaceVectorPure.Line, C = FaceVectorPure.Curve, K = FaceVectorPure.Control;

            // a square 1..3 x 1..3 (closed), a circle of radius 1 at (5, 5) in four cubics, an "O": two closed sub-paths
            var square = new List<El> { new El(1, 1, S, true), new El(3, 1, L, true), new El(3, 3, L, true), new El(1, 3, L, true), new El(1, 1, L, true) };
            const double kap = 0.5522847498;
            var circle = new List<El> { new El(6, 5, S, true) };
            void Q(double c1x, double c1y, double c2x, double c2y, double x, double y)
            { circle.Add(new El(c1x, c1y, K, true)); circle.Add(new El(c2x, c2y, K, true)); circle.Add(new El(x, y, C, true)); }
            Q(6, 5 + kap, 5 + kap, 6, 5, 6); Q(5 - kap, 6, 4, 5 + kap, 4, 5); Q(4, 5 - kap, 5 - kap, 4, 5, 4); Q(5 + kap, 4, 6, 5 - kap, 6, 5);
            var ring = new List<El> { new El(0, 0, S, true), new El(4, 0, L, true), new El(4, 4, L, true), new El(0, 4, L, true), new El(0, 0, L, true),
                                      new El(1, 1, S, true), new El(1, 3, L, true), new El(3, 3, L, true), new El(3, 1, L, true), new El(1, 1, L, true) };

            Try("path data", () =>
            {
                var d = FaceVectorPure.PathData(square, 1, 1, 1);
                Check(d.StartsWith("M 0 0 L 2 0") && d.EndsWith(" Z") && !d.Contains("-0"), "path: a square from the face's corner: " + d);
                var p = SbPath.Parse(new[] { d });
                Check(p.SubPaths == 1 && Near(p.Left, 0) && Near(p.Bottom, 0) && Near(p.Width, 2) && Near(p.Height, 2), "path: the square reads back 2 x 2 at 0, 0");
                var dc = FaceVectorPure.PathData(circle, 0, 0, 1);
                Check(dc.Split('C').Length - 1 == 4 && dc.EndsWith(" Z"), "path: the circle is four cubics, closed: " + dc);
                var pc = SbPath.Parse(new[] { dc });
                Check(pc.SubPaths == 1 && Near(pc.Left, 4) && Near(pc.Right, 6) && Near(pc.Bottom, 4) && Near(pc.Top, 6), "path: the circle's box is 4..6");
                var dr = FaceVectorPure.PathData(ring, 0, 0, 1);
                var pr = SbPath.Parse(new[] { dr });
                Check(pr.SubPaths == 2 && dr.Split('M').Length - 1 == 2 && dr.Split('Z').Length - 1 == 2 && Near(pr.Width, 4) && Near(pr.Height, 4), "path: an O has two closed sub-paths: " + dr);
                // an open line is not closed; a curve end with one control only is a line
                var open = FaceVectorPure.PathData(new List<El> { new El(0, 0, S), new El(1, 0, L) }, 0, 0, 1);
                Check(open == "M 0 0 L 1 0", "path: an open line has no Z: " + open);
                var odd = FaceVectorPure.PathData(new List<El> { new El(0, 0, S), new El(0.5, 1, K), new El(1, 0, C) }, 0, 0, 1);
                Check(odd == "M 0 0 L 1 0", "path: a curve with one control is a line: " + odd);
                // owner test 2026-12-09 22:20: a plain text's story says "mixed" (-1), which is no bullet or drop cap
                Check(!FaceVector.IsBulletOrDropCap(-1) && !FaceVector.IsBulletOrDropCap(0) && FaceVector.IsBulletOrDropCap(1) && FaceVector.IsBulletOrDropCap(2), "text: only a real bullet or drop cap refuses a text");
                Check(FaceVectorPure.PathData(null, 0, 0, 1) == "" && FaceVectorPure.PathData(new List<El>(), 0, 0, 1) == "", "path: nothing gives nothing");
                Check(FaceVectorPure.PathData(new List<El> { new El(double.NaN, 0, S), new El(1, 1, L) }, 0, 0, 1) == "M 1 1", "path: a point that is not a number is left out");
                Check(FaceVectorPure.PathData(new List<El> { new El(0.123456, 0, S) }, 0, 0, 1) == "M 0.1235 0", "path: four decimals, invariant");
            });

            Try("units", () =>
            {
                // a millimetre drawing: k = 1 / 25.4; the face's corner (ox, oy) is in inches already
                double k = 1 / 25.4;
                var mm = new List<El> { new El(25.4, 50.8, S, true), new El(76.2, 50.8, L, true), new El(76.2, 101.6, L, true), new El(25.4, 50.8, L, true) };
                var d = FaceVectorPure.PathData(mm, 1, 2, k);
                var p = SbPath.Parse(new[] { d });
                Check(Near(p.Left, 0) && Near(p.Bottom, 0) && Near(p.Width, 2) && Near(p.Height, 2), "units: a millimetre drawing gives inches from the face's corner: " + d);
                var b = FaceVectorPure.Box(mm);
                Check(b != null && Near(b[0], 25.4) && Near(b[3], 101.6), "units: the box is in the drawing's own units");
            });

            Try("colours", () =>
            {
                Check(FaceVectorPure.Hex(5, 255, 128, 0, 0, 0, 0, 0, 0) == "#ff8000", "colour: RGB");
                Check(FaceVectorPure.Hex(2, 0, 0, 0, 0, 0, 0, 100, 0) == "#000000" && FaceVectorPure.Hex(2, 0, 0, 0, 0, 0, 0, 0, 0) == "#ffffff"
                      && FaceVectorPure.Hex(2, 0, 0, 0, 100, 0, 0, 0, 0) == "#00ffff" && FaceVectorPure.Hex(2, 0, 0, 0, 0, 0, 0, 50, 0) == "#808080", "colour: CMYK");
                Check(FaceVectorPure.Hex(9, 0, 0, 0, 0, 0, 0, 0, 51) == "#333333", "colour: gray");
                Check(FaceVectorPure.Hex(3, 1, 2, 3, 4, 5, 6, 7, 8) == null, "colour: another model is converted by the caller");
                Check(FaceVectorPure.Hex(5, 300, -5, 16, 0, 0, 0, 0, 0) == "#ff0010", "colour: out of range is clamped");
                Check(FaceVectorPure.Mix("#000000", "#ffffff") == "#808080" && FaceVectorPure.Mix(null, "#123456") == "#123456" && FaceVectorPure.Mix("#abcdef", null) == "#abcdef" && FaceVectorPure.Mix(null, null) == null,
                      "colour: a fountain's average");
                var line = FaceVectorPure.LineOf("#000000", 0.02, true);
                Check(line != null && (double)line["w"] == 0.02 && (bool)line["behind"] && FaceVectorPure.LineOf("#000000", 0, false) == null && FaceVectorPure.LineOf(null, 1, false) == null, "colour: an outline pen");
            });

            Try("classes", () =>
            {
                (string, bool)? Cl(Proof3DCarve.Facts f) => Proof3DCarve.Classify(f);
                Check(Cl(new Proof3DCarve.Facts { IsText = true })?.Item1 == "vcut", "class: untyped text is V-cut");
                Check(Cl(new Proof3DCarve.Facts { FillFinish = "Polish" })?.Item1 == "polish", "class: the Polish fill is polish");
                Check(Cl(new Proof3DCarve.Facts { Panel = PanelsBuilder.Shadow }) == null, "class: a panel's drawn shadow is left off");
                var leaf = Cl(new Proof3DCarve.Facts { IsText = true, Paint = "Gold leaf" });
                Check(leaf?.Item1 == "vcut" && leaf?.Item2 == true, "class: leaf is metal V-cut");
                // leaf shine (owner 2026-12-15): leaf by its engraving type alone, or by a leaf gradient put on by hand
                var byType = Cl(new Proof3DCarve.Facts { Engrave = EngravingTypes.SilverLeaf });
                Check(byType?.Item1 == "vcut" && byType?.Item2 == true, "class: a Silver leaf engraving type with no paint tag is metal");
                Check(Cl(new Proof3DCarve.Facts { IsText = true, LeafFill = true })?.Item2 == true, "class: a leaf gradient put on by hand is metal");
                Check(Cl(new Proof3DCarve.Facts { IsText = true, Paint = EngravingTypes.LithichromePaint })?.Item2 == false
                      && Cl(new Proof3DCarve.Facts { Engrave = EngravingTypes.GoldLeaf, Paint = EngravingTypes.LithichromePaint })?.Item2 == false,
                      "class: paint (even over a leaf engraving type) is not metal");
                Check(Cl(new Proof3DCarve.Facts { Engrave = EngravingTypes.SunkPanel })?.Item1 == "sunkpanel", "class: a sunk panel");
                Check(Cl(new Proof3DCarve.Facts())?.Item1 == "surface", "class: an untyped shape is the face");
                var ids = new Proof3DCarve.Ids();
                int a = ids.Of("sunkpanel", false), b = ids.Of("vcut", false), c = ids.Of("vcut", false);
                Check(a == 1 && b == 2 && c == 2 && ids.ForPage(n => 0.25).Count == 2, "class: ids in the order met, one per class");
            });

            Try("leaf gradient", () =>
            {
                // leaf shine (owner 2026-12-15): Gold leaf's 7 stops as FillsPaints.Put gives them, read as CorelDRAW lists them
                // (start, the colours between, end; the ends may come twice)
                var gold = FillsPaints.BuiltIn.First(p => p.Name == "Gold leaf");
                var stops = gold.Stops.Select(x => { var i = x.IndexOf('@'); return (Hex: x.Substring(0, i), Pos: double.Parse(x.Substring(i + 1), CultureInfo.InvariantCulture)); }).ToList();
                var read = new List<(string, double)> { stops[0] };
                read.AddRange(stops);
                read.Add(stops[stops.Count - 1]);
                var g = FaceVectorPure.GradOf(45, read);
                Check(g != null && (double)g["angle"] == 45 && g["stops"].Count() == 7 && (string)g["stops"][3][0] == "#f7e7a6" && (double)g["stops"][3][1] == 52,
                      "leaf: the gradient keeps every stop once and its angle: " + g);
                Check((double)FaceVectorPure.GradOf(-90, read)["angle"] == 270 && FaceVectorPure.GradOf(0, new[] { ("#000000", 0.0) }) == null
                      && FaceVectorPure.GradOf(0, new[] { ("#000000", 50.0), ("bad", 0.0), ("#FFFFFF", 150.0) })["stops"].ToString(Newtonsoft.Json.Formatting.None) == "[[\"#000000\",50.0],[\"#ffffff\",100.0]]",
                      "leaf: angle 0..360, one stop is no gradient, a bad colour is left out, positions clamped");
                var many = Enumerable.Range(0, 80).Select(i => ("#" + (i * 3).ToString("x2") + "0000", i * 100.0 / 79)).ToList();
                var mg = FaceVectorPure.GradOf(0, many)["stops"];
                Check(mg.Count() == FaceVectorPure.MaxStops && (double)mg[0][1] == 0 && (double)mg.Last[1] == 100, "leaf: a gradient of many stops is thinned, its ends kept");
                var mix = FaceVectorPure.MixStops(read);
                Check(mix != null && mix != FaceVectorPure.Mix(stops[0].Hex, stops[stops.Count - 1].Hex) && Convert.ToInt32(mix.Substring(1, 2), 16) > 0xb0,
                      "leaf: the shape's colour is all its stops' average (lighter than the two dark ends'): " + mix);
                Check(FaceVectorPure.MixStops(new[] { ("#000000", 0.0), ("#ffffff", 100.0) }) == "#808080" && FaceVectorPure.MixStops(new (string, double)[0]) == null,
                      "leaf: two stops average to their middle; none is none");
                Check(FaceVectorPure.IsLeafName("Gold leaf") && FaceVectorPure.IsLeafName("Rose gold LEAF") && !FaceVectorPure.IsLeafName("Lithichrome paint") && !FaceVectorPure.IsLeafName(null),
                      "leaf: names of leaf");
                var sh = new FaceVectorPure.VShape { d = "M 0 0 L 1 0 L 1 1 Z", fill = mix, grad = g, metal = true, id = 1 };
                var plain = new FaceVectorPure.VShape { d = "M 0 0 L 1 0 L 1 1 Z", fill = mix, id = 1 };
                var p = FaceVectorPure.Payload(2, 2, new[] { sh }, null, null, false);
                Check((bool)p["shapes"][0]["metal"] && p["shapes"][0]["grad"]["stops"].Count() == 7 && FaceVectorPure.Payload(2, 2, new[] { plain }, null, null, false)["shapes"][0]["metal"] == null,
                      "leaf: the answer carries the gradient and metal");
                Check((string)p["hash"] != (string)FaceVectorPure.Payload(2, 2, new[] { plain }, null, null, false)["hash"], "leaf: the gradient and metal are in the hash");
            });

            Try("budget", () =>
            {
                long now = 0;
                var b = new FaceVectorPure.Budget(() => now) { MaxShapes = 3, MaxNodes = 100 };
                Check(b.Spend(10) && b.Spend(10) && b.Spend(10) && !b.Spend(10) && b.Out && !b.Spend(1), "budget: past the shapes it stops, and stays stopped");
                b.StartFace();
                Check(b.Out && b.CallOut, "budget: a limit of the call stops every face after it");
                var t = new FaceVectorPure.Budget(() => now) { FaceMs = 400, CallMs = 1200 };
                Check(t.Spend(5), "budget: in time");
                now = 401;
                // owner 2026-12-15 ("When I scale text up it is not showing on the monument face"): a shape already read when
                // the time runs out (a text's letters built from its font take the longest) is kept; the shapes after it stop
                Check(t.Spend(5) && t.Out && !t.CallOut && !t.Spend(5), "budget: past the face's time the shape just read is kept, then this face stops");
                t.StartFace();
                Check(!t.Out && t.Spend(5), "budget: the next face has its own time");
                now = 1300;
                Check(t.Spend(5) && t.CallOut && !t.Spend(5), "budget: past the call's time the shape just read is kept, then every face stops");
                var n = new FaceVectorPure.Budget(() => 0) { MaxNodes = 50 };
                Check(n.Spend(40) && !n.Spend(20), "budget: past the points it stops");
            });

            Try("answer", () =>
            {
                var shapes = new List<FaceVectorPure.VShape>
                {
                    new FaceVectorPure.VShape { d = FaceVectorPure.PathData(ring, 0, 0, 1), fill = "#000000", id = 1, src = 7 },
                    new FaceVectorPure.VShape { d = FaceVectorPure.PathData(square, 0, 0, 1), fill = null, line = FaceVectorPure.LineOf("#ffffff", 0.01, false), id = 2, src = 9, shadow = true }
                };
                var cls = new List<object> { new { id = 1, cls = "sunkpanel", profile = "floor", depth = 0.25, metal = false } };
                var p = FaceVectorPure.Payload(10, 8, shapes, cls, new Dictionary<string, int> { ["bitmap"] = 0, ["text"] = 2 }, false);
                Check((int)p["v"] == 1 && p["box"].Select(x => (double)x).SequenceEqual(new double[] { 0, 0, 10, 8 }) && (bool)p["partial"] == false, "answer: version, box and partial");
                var s0 = (JObject)p["shapes"][0];
                Check(new[] { "d", "rule", "fill", "granite", "a", "line", "id", "src" }.All(k => s0.Property(k) != null) && (string)s0["rule"] == "evenodd", "answer: each shape's keys");
                Check(p["shapes"][1]["shadow"] != null && s0["shadow"] == null, "answer: a drawn shadow is marked, the others not");
                Check(((JObject)p["skipped"]).Count == 1 && (int)p["skipped"]["text"] == 2, "answer: only the kinds met are skipped");
                Check((string)p["classes"][0]["cls"] == "sunkpanel", "answer: the classes");
                var h1 = (string)p["hash"];
                var h2 = (string)FaceVectorPure.Payload(10, 8, shapes, cls, new Dictionary<string, int> { ["text"] = 2 }, false)["hash"];
                Check(h1 == h2 && h1.Length == 16, "answer: the hash is stable");
                shapes[0].fill = "#111111";
                var h3 = (string)FaceVectorPure.Payload(10, 8, shapes, cls, new Dictionary<string, int> { ["text"] = 2 }, false)["hash"];
                Check(h3 != h1, "answer: a fill changes the hash");
                var h4 = (string)FaceVectorPure.Payload(10, 8, shapes, cls, new Dictionary<string, int> { ["text"] = 2 }, true)["hash"];
                Check(h4 != h3, "answer: partial changes the hash");
                var h5 = (string)FaceVectorPure.Payload(15, 12, shapes, cls, new Dictionary<string, int> { ["text"] = 2 }, true)["hash"];
                Check(h5 != h4, "answer: the face's size changes the hash (a resized face draws new carving maps)");
                var empty = FaceVectorPure.Payload(0, 0, null, null, null, true);
                Check(((JArray)empty["shapes"]).Count == 0 && ((JArray)empty["classes"]).Count == 0 && (bool)empty["partial"], "answer: an empty face");
            });

            // owner test 2026-12-09: a text names its own reason; every kind the page has words for is a kind sent
            Try("skip kinds", () =>
            {
                foreach (var kk in new[] { "text", "textfit", "textpath", "texteffect", "textframe", "textfont", "textpage", "back" })
                    Check(FaceVectorPure.SkipKinds.Contains(kk), "skip kinds: " + kk + " is one");
            });

            // correctness review 2026-12-09: each face page shape is read from its own linked copy, never an alike one's
            Try("linked copy pairing", () =>
            {
                // two rectangles ("3") on two layers: listed in another order on the stone; their pair marks pair them right
                var at = FaceText.PairTwins(new[] { "a1", "b2" }, new[] { "3", "3" }, new[] { "b2", "a1" }, new[] { "3", "3" });
                Check(at[0] == 1 && at[1] == 0, "pair: alike shapes are paired by their marks, not their order: " + string.Join(",", at));
                // no marks (linked before 0.1.8): a key that is on one shape each side pairs; two alike ones stay unpaired
                var old = FaceText.PairTwins(new string[] { null, null, null }, new[] { "t|Smith", "3", "3" }, new string[] { null, null, null }, new[] { "3", "3", "t|Smith" });
                Check(old[0] == 2 && old[1] == -1 && old[2] == -1, "pair: without marks only a key found once on each side pairs: " + string.Join(",", old));
                // a mark copied with a duplicate (on two shapes) is not trusted; the rest pair by a key found once
                var dup = FaceText.PairTwins(new[] { "x", "x" }, new[] { "t|A", "t|B" }, new[] { "x", null }, new[] { "t|B", "t|A" });
                Check(dup[0] == 1 && dup[1] == 0, "pair: a mark on two shapes falls back to the words: " + string.Join(",", dup));
                // a mark whose shapes are no longer alike (a text turned into curves on one side) is not paired by it
                var kind = FaceText.PairTwins(new[] { "m" }, new[] { "t|A" }, new[] { "m" }, new[] { "4" });
                Check(kind[0] == -1, "pair: one mark on two kinds of shape is not a pair");
                Check(FaceText.SameKeys(new[] { "3", "t|A" }, new[] { "t|A", "3" }) && !FaceText.SameKeys(new[] { "3", "t|A" }, new[] { "t|A" }) && !FaceText.SameKeys(new[] { "t|A" }, new[] { "t|B" }),
                      "pair: the two sides hold the same shapes whatever their order");
            });

            // correctness review 2026-12-09: the 3D view never opens a font file outside Windows' own font folders, even when
            // the first listed file there does not load
            Try("font files filtered", () =>
            {
                var win = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "x-bold.ttf");
                var vendor = @"C:\Program Files\Some Vendor\Fonts\x.ttf";
                var ok = LetteringFonts.WindowsFiles(new[] { win, vendor }, LetteringFonts.InWindowsFonts, out var elsewhere);
                Check(ok.Count == 1 && ok[0] == win && elsewhere, "fonts: a vendor's file is never in the list to open");
                var none = LetteringFonts.WindowsFiles(new[] { vendor }, LetteringFonts.InWindowsFonts, out elsewhere);
                Check(none.Count == 0 && elsewhere, "fonts: a font only in a vendor's folder gives nothing to open");
                var empty = LetteringFonts.WindowsFiles(null, LetteringFonts.InWindowsFonts, out elsewhere);
                Check(empty.Count == 0 && !elsewhere, "fonts: no file listed gives nothing (no other lookup)");
                Check(LetteringFonts.WindowsFace("  ", false, false, out _) == null, "fonts: no name, no font");
            });

            // owner test 2026-12-09: a linked copy on the stone's page moved back onto its face page (SbLinks.CopyOver moves
            // a face design by (MX - FX, MY - FY) onto the stone)
            Try("linked copy maths", () =>
            {
                // the face page's corner at (0, 0); the face's corner in its partner on the stone's page at (10, 5)
                var (x, y) = FaceText.MainToFace(12, 7, 0, 0, 10, 5);
                Check(Near(x, 2) && Near(y, 2), "twin: a point 2, 2 into the face on the stone is 2, 2 on the face page: " + x + ", " + y);
                var (x2, y2) = FaceText.MainToFace(-3, 4, -18, -12, -20, 1);
                Check(Near(x2, -1) && Near(y2, -9), "twin: with page corners off the origin: " + x2 + ", " + y2);
                var moved = FaceText.Shift(square, 2 - 10, 2 - 5);
                var mb = FaceVectorPure.Box(moved);
                Check(Near(mb[0], -7) && Near(mb[1], -2) && Near(mb[2], -5) && Near(mb[3], 0) && moved[0].Closed && moved[0].Kind == S, "twin: a path moved keeps its kinds");
                // a 10 x 8 in face at (0, 0) in inches; drawing units of a millimetre drawing (k = 1 / 25.4)
                Check(FaceText.Inside(new double[] { 2, 2, 4, 3 }, 1, 0, 0, 10, 8) && !FaceText.Inside(new double[] { 20, 2, 22, 3 }, 1, 0, 0, 10, 8)
                      && FaceText.Inside(new double[] { 25.4, 25.4, 50.8, 50.8 }, 1 / 25.4, 0, 0, 10, 8), "twin: a copy is used only when it lands on its face");
            });

            Try("text layout", () =>
            {
                // a fake font: every letter a 0.5 x 0.7 em box at 0.1 em, advance 0.7 em; no glyph for '#'
                FaceText.Glyph Box(char ch)
                {
                    if (ch == '#') return null;
                    var g = new FaceText.Glyph { Advance = 0.7 };
                    g.Path.AddRange(new[] { new El(0.1, 0, S, true), new El(0.6, 0, L, true), new El(0.6, 0.7, L, true), new El(0.1, 0.7, L, true), new El(0.1, 0, L, true) });
                    return g;
                }
                FaceText.Line One(string text, int align, double pitch = 0, double size = 2)
                {
                    var l = new FaceText.Line { Align = align, Pitch = pitch };
                    l.Runs.Add(new FaceText.Run { Text = text, GlyphOf = Box, Size = size });
                    return l;
                }
                var left = FaceText.Box(FaceText.Layout(new[] { One("AB", 0) }, 1, out var miss));
                Check(miss == 0 && Near(left[0], 0.2) && Near(left[2], 2.6) && Near(left[1], 0) && Near(left[3], 1.4), "layout: two letters from the left: " + string.Join(",", left));
                var mid = FaceText.Box(FaceText.Layout(new[] { One("AB", 1) }, 1, out _));
                Check(Near(mid[0], 0.2 - 1.4) && Near(mid[2], 2.6 - 1.4), "layout: centred on x = 0 by the advance width: " + string.Join(",", mid));
                var right = FaceText.Box(FaceText.Layout(new[] { One("AB", 2) }, 1, out _));
                Check(Near(right[2], 2.6 - 2.8), "layout: right aligned ends at x = 0");
                var two = FaceText.Layout(new[] { One("A", 1), One("A", 1, 3) }, 1, out _);
                var tb = FaceText.Box(two);
                Check(Near(tb[1], -3) && Near(tb[3], 1.4), "layout: the second line one pitch lower: " + string.Join(",", tb));
                FaceText.Layout(new[] { One("A#\r", 0) }, 1, out var miss2);
                Check(miss2 == 1, "layout: a character the font lacks is counted, a control character skipped");
                var sp = new FaceText.Line { Align = 0 };
                sp.Runs.Add(new FaceText.Run { Text = "A A", GlyphOf = Box, Size = 1, CharExtra = 0.1, WordExtra = 0.5 });
                var sb = FaceText.Box(FaceText.Layout(new[] { sp }, 1, out _));
                Check(Near(sb[2], 0.7 + 0.1 + 0.7 + 0.1 + 0.5 + 0.6), "layout: character and word spacing: " + sb[2]);
                // the matrix: turned 90 degrees and moved
                var turned = FaceText.Box(FaceText.Transform(FaceText.Layout(new[] { One("A", 0) }, 1, out _), new double[] { 0, -1, 1, 0, 5, 5 }));
                Check(Near(turned[0], 3.6) && Near(turned[2], 5) && Near(turned[1], 5.2) && Near(turned[3], 6.2), "transform: CorelDRAW's matrix: " + string.Join(",", turned));
                Check(FaceText.Variants(new double[] { 2, 0, 0, 2, 1, 1 }).Count == 2 && FaceText.Variants(new double[] { 1, 0, 0, 1, 1, 1 }).Count == 1
                      && Near(FaceText.Variants(new double[] { 2, 0, 0, 2, 1, 1 })[1][0], 1), "transform: a scaled matrix is tried without its scale too");
                Check(FaceText.Upright(new double[] { 1, 0, 0, 1, 0, 0 }) && !FaceText.Upright(new double[] { 0, -1, 1, 0, 0, 0 }), "transform: upright");
                // a curve's box is the curve's, not its control points'
                var bump = new List<El> { new El(0, 0, S), new El(0, 1, K), new El(1, 1, K), new El(1, 0, C) };
                var bb = FaceText.Box(bump);
                Check(Near(bb[3], 0.75, 0.01), "box: a curve's top, not its controls': " + bb[3]);
            });

            Try("text fit", () =>
            {
                // built 2 x 1 at (0, 0); CorelDRAW says 2 x 1 at (10, 20): moved by (10, 20)
                var r = FaceText.Fit(new double[] { 0, 0, 2, 1 }, new double[] { 10, 20, 2, 1 }, 1, out var dx, out var dy);
                Check(r == null && Near(dx, 10) && Near(dy, 20), "fit: the same size is moved onto CorelDRAW's box: " + r);
                Check(FaceText.Fit(new double[] { 0, 0, 2.04, 1.01 }, new double[] { 0, 0, 2, 1 }, 1, out _, out _) == null, "fit: within the tolerance (kerning)");
                var bad = FaceText.Fit(new double[] { 0, 0, 2.5, 1 }, new double[] { 0, 0, 2, 1 }, 1, out _, out _);
                Check(bad != null && bad.Contains("CorelDRAW says"), "fit: another width is refused: " + bad);
                Check(FaceText.Fit(new double[] { 0, 0, 2, 1.2 }, new double[] { 0, 0, 2, 1 }, 1, out _, out _) != null, "fit: another height is refused");
                Check(FaceText.Fit(new double[] { 0, 0, 2, 1 }, new double[] { 0, 0, 0, 0 }, 1, out _, out _) != null, "fit: no box from CorelDRAW is refused (a page not in front)");
                Check(FaceText.Fit(null, new double[] { 0, 0, 2, 1 }, 1, out _, out _) != null, "fit: no letters is refused");
                // two lines: built 3 tall with 2 of pitch; CorelDRAW 4 tall: the pitch x 1.5
                var f = FaceText.PitchScale(3, 2, 4);
                Check(f != null && Near(f.Value, 1.5), "fit: the line pitch scale: " + f);
                Check(FaceText.PitchScale(3, 2, 10) == null && FaceText.PitchScale(3, 0, 4) == null, "fit: a pitch far off is not fitted");
                // owner 2026-12-10 (every installed font): letters near CorelDRAW's box are set onto it; far off they are not
                var sq = new List<FaceVectorPure.El> { new FaceVectorPure.El(0, 0, FaceVectorPure.Start, true), new FaceVectorPure.El(2.5, 1, FaceVectorPure.Line, true) };
                var on = FaceText.Stretch(sq, new double[] { 0, 0, 2.5, 1 }, new double[] { 10, 20, 2, 1.1 }, out var sx, out var sy);
                Check(on != null && Near(sx, 0.8) && Near(sy, 1.1) && Near(on[0].X, 10) && Near(on[0].Y, 20) && Near(on[1].X, 12) && Near(on[1].Y, 21.1), "stretch: set onto CorelDRAW's box");
                Check(FaceText.Stretch(sq, new double[] { 0, 0, 2.5, 1 }, new double[] { 0, 0, 1, 1 }, out _, out _) == null, "stretch: far off is refused");
                // a character the font lacks: its symbol place (U+F000 + c), then the spare font, asked once
                var gA = new FaceText.Glyph { Advance = 1 }; var gS = new FaceText.Glyph { Advance = 2 }; var gX = new FaceText.Glyph { Advance = 3 };
                int asks = 0;
                var of = FaceText.WithSpares(c => c == 'A' ? gA : c == (char)(0xF000 + 'B') ? gS : null, () => { asks++; return c => c == 'C' ? gX : null; });
                Check(of('A') == gA && of('B') == gS && asks == 0, "spares: the font's own glyph and its symbol place first");
                Check(of('C') == gX && of('D') == null && of('C') == gX && asks == 1, "spares: the spare font, asked for once");
            });

            // owner 2026-12-15 ("When I scale text up it is not showing on the monument face"; scaled by its corner handles or
            // given a bigger font size, still inside the face): the letters built from the font are set onto CorelDRAW's box
            // of the text whatever its size, wherever CorelDRAW keeps the scale (its matrix, its font size, both or neither)
            Try("bigger text", () =>
            {
                // the fake font of "text layout": every letter a 0.5 x 0.7 em box, advance 0.7 em; "AB" at an em of 1 is 1.2 x 0.7
                FaceText.Glyph G(char ch)
                {
                    var g = new FaceText.Glyph { Advance = 0.7 };
                    g.Path.AddRange(new[] { new El(0.1, 0, S, true), new El(0.6, 0, L, true), new El(0.6, 0.7, L, true), new El(0.1, 0.7, L, true), new El(0.1, 0, L, true) });
                    return g;
                }
                List<FaceText.Line> Text(double em)
                {
                    var l = new FaceText.Line { Align = 0 };
                    l.Runs.Add(new FaceText.Run { Text = "AB", GlyphOf = G, Size = em });
                    return new List<FaceText.Line> { l };
                }
                bool OnBox(List<El> got, double[] m, double tol) { var b = FaceText.Box(got); return b != null && Near(b[0], m[0], tol) && Near(b[1], m[1], tol) && Near(b[2] - b[0], m[2], tol) && Near(b[3] - b[1], m[3], tol); }
                var one = new double[] { 1, 0, 0, 1, 0, 0 };
                foreach (var s in new[] { 1.0, 1.2, 1.5, 2, 3, 6 })
                {
                    var measured = new[] { 5, 4, 1.2 * s, 0.7 * s };
                    // neither the matrix nor the font size read carries the scale
                    var got = FaceVector.Built(Text(1), one, measured, 1, out var why, out _);
                    Check(got != null && OnBox(got, measured, 1e-6 * s + 1e-9), "bigger text: x " + s + " (the scale only in CorelDRAW's box) is set onto it: " + why);
                    // the font size read carries it (a bigger font size)
                    got = FaceVector.Built(Text(s), one, measured, 1, out why, out _);
                    Check(got != null && OnBox(got, measured, 1e-6 * s + 1e-9), "bigger text: x " + s + " in the font size: " + why);
                    // the matrix carries it (corner handles)
                    got = FaceVector.Built(Text(1), new double[] { s, 0, 0, s, 3, 3 }, measured, 1, out why, out _);
                    Check(got != null && OnBox(got, measured, 1e-6 * s + 1e-9), "bigger text: x " + s + " in the matrix: " + why);
                    // both carry it (the size read is the size seen, the matrix scales too)
                    got = FaceVector.Built(Text(s), new double[] { s, 0, 0, s, 3, 3 }, measured, 1, out why, out _);
                    Check(got != null && OnBox(got, measured, 1e-6 * s + 1e-9), "bigger text: x " + s + " in the font size and the matrix: " + why);
                    // and handles that stretched it only across (x 1.1 wider) on top of the size
                    var wide = new[] { 5, 4, 1.2 * s * 1.1, 0.7 * s };
                    got = FaceVector.Built(Text(1), one, wide, 1, out why, out _);
                    Check(got != null && OnBox(got, wide, 1e-6 * s + 1e-9), "bigger text: x " + s + " and 10 % wider: " + why);
                }
                // what is not the text's letters is still refused (three times as wide but no taller: another text)
                Check(FaceVector.Built(Text(1), one, new double[] { 0, 0, 1.2 * 3, 0.7 }, 1, out var no, out _) == null && no != null, "bigger text: letters of another shape are not set onto the box");
                Check(FaceVector.Built(Text(1), one, new double[] { 0, 0, 1.2 * 3, 0.7 * 0.6 }, 1, out _, out _) == null, "bigger text: far off across and up is refused");
                // a drawn curve CorelDRAW gives in another frame (unscaled, at the origin) is set onto its box; one on its box is
                // used as it is; one of another shape is not used (the letters are built from the font instead)
                var curve = new List<El> { new El(0, 0, S, true), new El(2, 0, L, true), new El(2, 1, L, true), new El(0, 1, L, true), new El(0, 0, L, true) };
                var moved = FaceText.CurveOnBox(curve, new double[] { 10, 20, 6, 3 }, 1, out var cn);
                Check(moved != null && OnBox(moved, new double[] { 10, 20, 6, 3 }, 1e-6), "bigger text: a drawn curve off CorelDRAW's box is set onto it: " + (moved == null ? "none" : string.Join(",", FaceText.Box(moved))));
                var same = FaceText.CurveOnBox(curve, new double[] { 0, 0, 2.01, 1 }, 1, out cn);
                Check(same != null && same.Count == curve.Count && Near(same[1].X, 2) && cn == null, "bigger text: a drawn curve on CorelDRAW's box is used as it is");
                Check(FaceText.CurveOnBox(curve, new double[] { 0, 0, 1, 3 }, 1, out _) == null, "bigger text: a drawn curve of another shape than the box is not used");
                Check(FaceText.CurveOnBox(curve, null, 1, out cn) != null, "bigger text: with no box (its page not in front) the curve is used as before");
                // the face's change mark: a new font size (or font) makes the face read again
                Check(Proof3DStone.TextMark("Smith", 24, "Arial", false, false) != Proof3DStone.TextMark("Smith", 36, "Arial", false, false)
                      && Proof3DStone.TextMark("Smith", 24, "Arial", false, false) != Proof3DStone.TextMark("Smith", 24, "Times New Roman", false, false)
                      && Proof3DStone.TextMark("Smith", 24, "Arial", false, false) != Proof3DStone.TextMark("Smith", 24, "Arial", true, false)
                      && Proof3DStone.TextMark("Smith", 24, "Arial", false, false) == Proof3DStone.TextMark("Smith", 24, "Arial", false, false),
                      "bigger text: the face's mark changes with the font size, the font and its style");
            });

            // the glyphs of a real font file (Arial, in Windows' own fonts): "HH" at 72 pt is 1.284 x 0.716 in (Arial's H:
            // advance 1479, side bearings 164, cap height 1467 of 2048 units)
            Try("text glyphs (Arial)", () =>
            {
                var file = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
                if (!System.IO.File.Exists(file)) return;
                Check(LetteringFonts.InWindowsFonts(file) && !LetteringFonts.InWindowsFonts(@"C:\Program Files\Some Vendor\Fonts\arial.ttf")
                      && !LetteringFonts.InWindowsFonts(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "sub", "x.ttf")) && !LetteringFonts.InWindowsFonts(null),
                      "fonts: only files in Windows' own font folders");
                var face = new System.Windows.Media.GlyphTypeface(new Uri(file));
                var gl = FaceText.GlyphOf(face);
                var line = new FaceText.Line { Align = 0 };
                line.Runs.Add(new FaceText.Run { Text = "HH", GlyphOf = gl, Size = 1 });
                var pts = FaceText.Layout(new[] { line }, 1, out var miss);
                var b = FaceText.Box(pts);
                Check(miss == 0 && b != null && Near(b[2] - b[0], 1.2842, 0.01) && Near(b[3] - b[1], 0.7163, 0.01) && Near(b[1], 0, 0.005) && Near(b[0], 0.0801, 0.01),
                      "glyphs: Arial HH is 1.284 x 0.716 at an em of 1: " + (b == null ? "none" : string.Join(",", b.Select(v => Math.Round(v, 4)))));
                Check(pts.Count(e => e.Kind == S) == 2 && pts.All(e => e.Closed), "glyphs: two closed outlines");
                line.Align = 1;
                var c = FaceText.Box(FaceText.Layout(new[] { line }, 1, out _));
                Check(Near(c[0] + c[2], 0, 0.01), "glyphs: centred HH is even about x = 0");
                Check(gl('\u0001') == null || gl('\u0001').Path.Count == 0, "glyphs: a control character has no outline");
                Check(Near(FaceText.SpaceAdvance(face), 569.0 / 2048, 0.005), "glyphs: Arial's space advance");
                var d = FaceVectorPure.PathData(pts, 0, 0, 1);
                var p = SbPath.Parse(new[] { d });
                Check(p.SubPaths == 2 && Near(p.Width, 1.2842, 0.02), "glyphs: the path data reads back");
            });

            // owner, 2026-12-09: a font's outlines asked of Windows by its name (GdiGlyphs, the last way): Arial's "HH" as from its file
            Try("text glyphs from Windows (Arial)", () =>
            {
                if (!System.IO.File.Exists(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf"))) return;
                var info = GdiGlyphs.Describe("Arial", false, false);
                Check(info != null && info.Em == 2048 && info.Family == "Arial" && LetteringFonts.SameFont("Arial", info.Family, info.Face, info.Full),
                      "gdi: Windows says Arial is Arial with an em of 2048: " + (info == null ? "nothing" : info.Family + " / " + info.Full + " / " + info.Em));
                var other = GdiGlyphs.Describe("No Such Font 9q7", false, false);
                Check(other == null || !LetteringFonts.SameFont("No Such Font 9q7", other.Family, other.Face, other.Full), "gdi: a font Windows does not have is never taken for it");
                var f = GdiGlyphs.Font("Arial", false, false, out _);
                Check(f != null && Near(f.Space, 569.0 / 2048, 0.005) && f.Height > 1 && f.Height < 1.3, "gdi: Arial's space advance and height: " + (f == null ? "none" : f.Space + ", " + f.Height));
                if (f == null) return;
                var line = new FaceText.Line { Align = 0 };
                line.Runs.Add(new FaceText.Run { Text = "HH", GlyphOf = f.GlyphOf, Size = 1 });
                var pts = FaceText.Layout(new[] { line }, 1, out var miss);
                var b = FaceText.Box(pts);
                Check(miss == 0 && b != null && Near(b[2] - b[0], 1.2842, 0.01) && Near(b[3] - b[1], 0.7163, 0.01) && Near(b[1], 0, 0.005),
                      "gdi: Arial HH from Windows is 1.284 x 0.716 at an em of 1: " + (b == null ? "none" : string.Join(",", b.Select(v => Math.Round(v, 4)))));
                Check(pts.Count(e => e.Kind == S) == 2 && pts.All(e => e.Closed), "gdi: two closed outlines");
                var o = FaceText.Box(FaceText.Layout(new[] { new FaceText.Line { Runs = { new FaceText.Run { Text = "o", GlyphOf = f.GlyphOf, Size = 1 } } } }, 1, out _));
                Check(o != null && o[3] - o[1] > 0.5 && pts.Count > 0, "gdi: a round letter (curves) has its height");
                Check(f.GlyphOf('￾') == null || f.GlyphOf('￾').Path.Count == 0, "gdi: a character not in the font has no outline");
            });

            // the GGO_NATIVE outline buffer parsed (pure): a square of lines, and a quadratic spline of three points
            Try("gdi outline parsing", () =>
            {
                var buf = new List<byte>();
                void I32(int v) => buf.AddRange(BitConverter.GetBytes(v));
                void U16(int v) => buf.AddRange(BitConverter.GetBytes((ushort)v));
                void Fx(double v) { int whole = (int)Math.Floor(v); U16((int)Math.Round((v - whole) * 65536)); buf.AddRange(BitConverter.GetBytes((short)whole)); }
                // contour 1: start (0,0), lines to (10,0) (10,10) (0,10)
                I32(16 + 4 + 3 * 8); I32(24); Fx(0); Fx(0);
                U16(1); U16(3); Fx(10); Fx(0); Fx(10); Fx(10); Fx(0); Fx(10);
                // contour 2: start (20,0), a qspline with controls (20,10) (30,10) ending at (30,0)
                I32(16 + 4 + 3 * 8); I32(24); Fx(20); Fx(0);
                U16(2); U16(3); Fx(20); Fx(10); Fx(30); Fx(10); Fx(30); Fx(0);
                var els = GdiGlyphs.Parse(buf.ToArray(), buf.Count, 10);
                Check(els.Count(e => e.Kind == S) == 2 && els.All(e => e.Closed), "gdi parse: two closed contours: " + els.Count);
                var sq = FaceText.Box(els.Take(4).ToList());
                Check(sq != null && Near(sq[0], 0) && Near(sq[2], 1) && Near(sq[3], 1), "gdi parse: the square is 1 x 1 at an em of 10");
                Check(els.Count(e => e.Kind == FaceVectorPure.Curve) == 2 && Near(els.Last().X, 3) && Near(els.Last().Y, 0), "gdi parse: the spline is two curves ending at its last point");
                var mid = els.Where(e => e.Kind == FaceVectorPure.Curve).First();
                Check(Near(mid.X, 2.5) && Near(mid.Y, 1), "gdi parse: the first spline piece ends half way between its two controls: " + mid.X + ", " + mid.Y);
                Check(GdiGlyphs.Parse(new byte[] { 1, 2, 3 }, 3, 1).Count == 0 && GdiGlyphs.Parse(null, 0, 1).Count == 0, "gdi parse: a broken buffer gives nothing");
            });

            Try("old way refusal", () =>
            {
                var behind = Proof3DArt.OldWayRefusal("Back", false, new double[] { 0, 0, 2, 1 });
                Check(behind != null && behind.Contains("Back page tab"), "old way: with its face page behind no copy is made, and the note says to click its tab: " + behind);
                Check(Proof3DArt.OldWayRefusal("Back", true, new double[] { 0, 0, 0, 0 }) != null && Proof3DArt.OldWayRefusal("Back", true, null) != null, "old way: a design not measured on its page is not copied");
                Check(Proof3DArt.OldWayRefusal("Back", true, new double[] { 1, 1, 2, 1 }) == null, "old way: in front and measured, it is made");
            });

            return fails;
        }
    }
}
