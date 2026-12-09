using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mc = MonuCad;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks of Import Monu-Cad without CorelDRAW (tools\check-build.ps1 runs <see cref="SelfTest"/>): the piece / open
    /// outline / art rules of <see cref="MonuCadPlan"/> on made-up outlines, the outline path (<see cref="MonuCadDraw.Append"/>),
    /// the warnings in plain words, and, only on a PC that has the Monu-Cad demo (C:\MONU-CAD_Win'95, never written to,
    /// nothing copied), the numbers of the plan on the demo drawings and emblems. Writes nothing anywhere.
    /// Piece counts are the plan's closed outlines: the open die/base outlines it lists are closed and marked as granite
    /// pieces in CorelDRAW (owner, 2026-12-08), which this test cannot do, so FE01 and FE02 have 2 closed pieces and 4
    /// open outlines here, and DD02 0 and 3 (its die, base and base top line; the panel lines and the double arcs inside
    /// the die are art since the review of 2026-12-08).
    /// </summary>
    public static class MonuCadSelfTest
    {
        /// <summary>The Monu-Cad demo folder on the developer's PC (read only).</summary>
        private const string DemoRoot = @"C:\MONU-CAD_Win'95";

        public static List<string> SelfTest()
        {
            var bad = new List<string>();
            void Check(bool ok, string what) { if (!ok) bad.Add(what); }
            try { Synthetic(Check); } catch (Exception ex) { bad.Add("made-up outlines: " + ex.Message); }
            try { Demo(Check); } catch (Exception ex) { bad.Add("demo files: " + ex.Message); }
            return bad;
        }

        // ------------------------------------------------------------------ made-up outlines

        private static Mc.PathPrim Poly(bool closed, string layer, params double[] xy)
        {
            var v = new List<Mc.Vtx>();
            for (int i = 0; i + 1 < xy.Length; i += 2) v.Add(new Mc.Vtx(xy[i], xy[i + 1], 0));
            return new Mc.PathPrim { Layer = layer, V = v, Closed = closed };
        }

        private static Mc.PathPrim Square(double x, double y, double s) => Poly(true, Mc.McdLayers.Geometry, x, y, x + s, y, x + s, y + s, x, y + s);

        private static void Synthetic(Action<bool, string> check)
        {
            var g = Mc.McdLayers.Geometry;

            var one = MonuCadPlan.Make(new List<Mc.Prim> { Square(0, 0, 10) }, new double[] { 0, 0, 10, 10 }, false);
            check(one.Pieces.Count == 1 && one.Art.Count == 0 && one.Candidates.Count == 0, "a closed square should be 1 piece (pieces " + one.Pieces.Count + ")");
            check(Math.Abs(one.Cx - 5) < 1e-9 && Math.Abs(one.Cy - 5) < 1e-9, "the middle of one square should be 5, 5");

            var nested = MonuCadPlan.Make(new List<Mc.Prim> { Square(0, 0, 10), Square(3, 3, 4) }, new double[] { 0, 0, 10, 10 }, false);
            check(nested.Pieces.Count == 1 && nested.Art.Count == 1, "a square inside a square should be 1 piece and 1 art (" + nested.Pieces.Count + ", " + nested.Art.Count + ")");

            var two = MonuCadPlan.Make(new List<Mc.Prim> { Square(0, 0, 10), Square(10, 0, 10) }, new double[] { 0, 0, 20, 10 }, false);
            check(two.Pieces.Count == 2, "two touching squares should be 2 pieces (" + two.Pieces.Count + ")");

            var u = Poly(false, g, 0, 10, 0, 0, 20, 0, 20, 10);
            var tiny = Square(5, 5, 0.2);
            var loose = MonuCadPlan.Make(new List<Mc.Prim> { u, tiny }, new double[] { 0, 0, 20, 10 }, false);
            check(loose.Pieces.Count == 0 && loose.Art.Contains(tiny) && loose.Candidates.Contains(u),
                "a tiny closed curve should be art and a long open U an outline to close (pieces " + loose.Pieces.Count + ", candidates " + loose.Candidates.Count + ")");

            var inside = Poly(false, g, 2, 5, 8, 5);   // a short open line on the die: art, not an outline to close
            var art = MonuCadPlan.Make(new List<Mc.Prim> { Square(0, 0, 10), inside }, new double[] { 0, 0, 10, 10 }, false);
            check(art.Candidates.Count == 0 && art.Art.Contains(inside), "an open line inside the piece should be art");

            var sq = MonuCadPlan.Poly(Square(0, 0, 10));
            check(MonuCadPlan.InOrOn(new Mc.Pt(10, 5), sq), "a point on the outline should count as inside");
            check(!MonuCadPlan.InOrOn(new Mc.Pt(10.2, 5), sq), "a point 0.2 in outside should not count as inside");

            var bez = Mc.ArcSegments.ToBeziers(new Mc.Vtx(0, 0, 1), new Mc.Vtx(2, 0, 0));
            check(bez.Count == 2, "a half circle (bulge 1) should be 2 Beziers (" + bez.Count + ")");
            if (bez.Count > 0) check(Math.Abs(bez[bez.Count - 1].P3.X - 2) < 1e-9 && Math.Abs(bez[bez.Count - 1].P3.Y) < 1e-9, "the last Bezier should end on the next point");

            var svg = MonuCadDraw.ToPath(Square(0, 0, 10), 0, 0).ToSvg();
            check(Count(svg, 'M') == 1 && Count(svg, 'L') == 3 && Count(svg, 'Z') == 1, "a closed square should be M, 3 L and Z, no line back to the start (" + svg + ")");
            var arcLast = new Mc.PathPrim { Layer = g, Closed = true, V = new List<Mc.Vtx> { new Mc.Vtx(0, 0, 0), new Mc.Vtx(4, 0, 0), new Mc.Vtx(4, 4, 1) } };
            var svg2 = MonuCadDraw.ToPath(arcLast, 0, 0).ToSvg();
            check(Count(svg2, 'C') == 2 && Count(svg2, 'L') == 1 && Count(svg2, 'Z') == 1, "a closed outline whose last side is an arc should start after a straight side (" + svg2 + ")");
            var moved = MonuCadDraw.ToPath(Square(0, 0, 1), 3, 4).ToSvg();
            check(moved.StartsWith("M 3 -4", StringComparison.Ordinal), "the outline should be moved by dx, dy (" + moved + ")");

            var emblem = MonuCadPlan.Make(new List<Mc.Prim> { Square(0, 0, 10), Square(3, 3, 4), Poly(false, g, 0, 0, 5, 5) }, new double[] { 0, 0, 10, 10 }, true);
            check(emblem.Pieces.Count == 0 && emblem.Emblems.Count == 1 && emblem.Emblems[0].Paths.Count == 3, "an emblem file should be 1 emblem of all its outlines and no piece");

            var words = new Mc.TextPrim { Layer = Mc.McdLayers.Text, Item = 2, X = 5, Y = 5, H = 1, Text = "smith" };
            var block = MonuCadPlan.Make(new List<Mc.Prim> { Square(0, 0, 10), new Mc.PathPrim { Layer = Mc.McdLayers.Lettering, Item = 2, Closed = true, V = Square(4, 5, 1).V }, words },
                new double[] { 0, 0, 10, 10 }, false);
            check(block.Lettering.Count == 1 && block.Lettering[0].Words == "SMITH" && block.Texts.Count == 1, "a lettering block should carry its words in capitals");

            // a framed block whose font is missing: the reader still draws the frame, alone; it is a frame, and no line counts
            var l = Mc.McdLayers.Lettering;
            var frameOnly = new Mc.PathPrim { Layer = l, Item = 3, Closed = true, V = Poly(true, l, 1, 1, 9, 1, 9, 4, 1, 4).V };
            var noFont = MonuCadPlan.Make(new List<Mc.Prim> { Square(0, 0, 10), frameOnly,
                    new Mc.TextPrim { Layer = Mc.McdLayers.Text, Item = 3, X = 5, Y = 2.5, H = 1, Text = "jones" },
                    new Mc.TextPrim { Layer = Mc.McdLayers.Text, Item = 3, X = 5, Y = 1.2, H = 1, Text = "1900-1980" } },
                new double[] { 0, 0, 10, 10 }, false);
            check(noFont.Lettering.Count == 1 && noFont.Lettering[0].Words == "" && noFont.Texts.Count == 2,
                "a frame alone (font missing) should not count its words (\"" + (noFont.Lettering.Count == 1 ? noFont.Lettering[0].Words : "") + "\")");
            check(MonuCadDraw.Frames(noFont.Lettering[0].Paths, noFont.Lettering[0].LinesHeight).Count == 1, "a frame alone should still be taken for a frame (never filled)");
            var oneLetter = new Mc.PathPrim { Layer = l, Item = 4, Closed = true, V = Poly(true, l, 4, 5, 4.2, 5, 4.2, 6, 4, 6).V };
            check(MonuCadDraw.Frames(new List<Mc.PathPrim> { oneLetter }, 2).Count == 0, "a lone letter shorter than its lines should not be taken for a frame");

            // two lines, the second one's font missing: only the drawn line counts
            var mixed = MonuCadPlan.Make(new List<Mc.Prim> { Square(0, 0, 10),
                    new Mc.PathPrim { Layer = l, Item = 5, Closed = true, V = Poly(true, l, 4, 6, 5, 6, 5, 7, 4, 7).V },
                    new Mc.TextPrim { Layer = Mc.McdLayers.Text, Item = 5, X = 5, Y = 6, H = 1, Text = "brown" },
                    new Mc.TextPrim { Layer = Mc.McdLayers.Text, Item = 5, X = 5, Y = 4, H = 1, Text = "at rest" } },
                new double[] { 0, 0, 10, 10 }, false);
            check(mixed.Lettering.Count == 1 && mixed.Lettering[0].Words == "BROWN" && mixed.Lettering[0].Heights == "1",
                "a line whose font is missing should not count (\"" + (mixed.Lettering.Count == 1 ? mixed.Lettering[0].Words : "") + "\")");

            // no closed piece: a long open line inside the drawing (a panel line) is art, the outer outline is to close
            var outer = Poly(false, g, 0, 0, 0, 10, 20, 10, 20, 0);
            var panelLine = Poly(false, g, 4, 3, 4, 7, 16, 7, 16, 3);
            var noPiece = MonuCadPlan.Make(new List<Mc.Prim> { outer, panelLine }, new double[] { 0, 0, 20, 10 }, false);
            check(noPiece.Candidates.Contains(outer) && noPiece.Art.Contains(panelLine),
                "with no closed piece, only open outlines near the drawing's edge should be closed (candidates " + noPiece.Candidates.Count + ")");

            check(MonuCadImport.Plain("missing font Roman", out var font) != null && font, "a missing font should be told as a font");
            check((MonuCadImport.Plain("no letter q in Roman", out _) ?? "").Contains("has no letter q"), "a missing letter should be told in plain words");
            check(MonuCadImport.Plain("", out _) == null, "an empty warning should be left out");
        }

        private static int Count(string s, char c) => s.Count(x => x == c);

        // ------------------------------------------------------------------ the Monu-Cad demo (only where it is installed)

        private sealed class Want { public int Pieces = 1, Candidates; public bool AtLeastOneCandidate; }

        private static readonly Dictionary<string, Want> Expected = new Dictionary<string, Want>(StringComparer.OrdinalIgnoreCase)
        {
            ["Demo_SM01"] = new Want(), ["Demo_SM02"] = new Want(), ["Demo_SD01"] = new Want(), ["Demo_SD02"] = new Want(),
            ["Demo_SSL01"] = new Want(), ["Demo_SSL02"] = new Want(), ["Demo_DSL01"] = new Want(), ["Demo_DSL02"] = new Want(),
            ["Demo_DF01"] = new Want(), ["Demo_DF02"] = new Want(), ["Demo_DD01"] = new Want(),
            ["Demo_FE01"] = new Want { Pieces = 2, Candidates = 4 }, ["Demo_FE02"] = new Want { Pieces = 2, Candidates = 4 },
            ["Demo_DD02"] = new Want { Pieces = 0, Candidates = 3 },
        };

        private static void Demo(Action<bool, string> check)
        {
            var mcdDir = Path.Combine(DemoRoot, "Mcd");
            var mccDir = Path.Combine(DemoRoot, "Mcc");
            if (!Directory.Exists(mcdDir)) return;            // not on this PC: nothing to check
            var fonts = Mc.FontLibrary.Find(mcdDir);
            var lib = fonts == null ? null : new Mc.FontLibrary(fonts);
            var opts = new Mc.ConvertOptions { FontsDir = fonts };

            var mcd = Directory.GetFiles(mcdDir, "*.mcd").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            check(mcd.Count == 14, "the demo should have 14 drawings (" + mcd.Count + ")");
            foreach (var f in mcd)
            {
                var name = Path.GetFileNameWithoutExtension(f);
                Mc.ConvertedDrawing dr;
                try { dr = Mc.MonuCadConverter.Convert(f, opts, lib); }
                catch (Exception ex) { check(false, name + " did not convert: " + ex.Message); continue; }
                var plan = MonuCadPlan.Make(dr, false);
                if (Expected.TryGetValue(name, out var want))
                {
                    check(plan.Pieces.Count == want.Pieces, name + ": " + want.Pieces + " closed pieces expected, " + plan.Pieces.Count + " found");
                    if (want.AtLeastOneCandidate) check(plan.Candidates.Count >= 1, name + ": open outlines to close expected, none found");
                    else check(plan.Candidates.Count == want.Candidates, name + ": " + want.Candidates + " open outlines to close expected, " + plan.Candidates.Count + " found");
                }
                // with no fonts folder: no lettering is drawn, so none counts, and a frame left alone is still a frame
                // (drawn as a line, never a filled panel)
                var bare = MonuCadPlan.Make(Mc.MonuCadConverter.Convert(f, new Mc.ConvertOptions(), null), false);
                check(bare.Lettering.All(b => b.Words.Length == 0), name + ": with no fonts no lettering line should count");
                check(bare.Lettering.All(b => b.Paths.Count != 1 || MonuCadDraw.Frames(b.Paths, b.LinesHeight).Count == 1),
                    name + ": with no fonts a frame alone should be taken for a frame");
                if (fonts == null) continue;                  // the counts below include the lettering, drawn with the fonts

                if (name.Equals("Demo_SM02", StringComparison.OrdinalIgnoreCase))
                {
                    check(Near(dr.Width, 24) && Near(dr.Height, 12), name + ": 24 x 12 in expected, " + dr.Width + " x " + dr.Height);
                    check(dr.ClosedCount == 67 && dr.OpenCount == 160, name + ": 67 closed / 160 open expected, " + dr.ClosedCount + " / " + dr.OpenCount);
                }
                if (name.Equals("Demo_DD01", StringComparison.OrdinalIgnoreCase))
                {
                    check(Near(dr.Width, 50.2) && Near(dr.Height, 29.28), name + ": 50.2 x 29.28 in expected, " + dr.Width + " x " + dr.Height);
                    check(dr.ClosedCount == 170 && dr.OpenCount == 53, name + ": 170 closed / 53 open expected, " + dr.ClosedCount + " / " + dr.OpenCount);
                    var boxes = plan.Pieces.Select(p => MonuCadPlan.BoxOf(MonuCadPlan.Poly(p))).ToList();
                    bool outside = plan.Emblems.Any(b => MonuCadPlan.OwnerOf(MonuCadPlan.BoxOf(b.Paths.SelectMany(p => MonuCadPlan.Poly(p))), boxes) < 0);
                    check(outside, name + ": its emblem base should lie outside the piece");
                }
                if (plan.Lettering.Count > 0)
                    check(plan.Lettering.Any(b => b.Words.Length > 0), name + ": its lettering should carry words (for Letter count)");

                // joining per layer and drawing item gives the same outlines as the converter's per-layer join
                int closed = dr.ClosedCount, open = dr.OpenCount;
                foreach (var p in dr.Raw) p.Item = -1;
                var perLayer = Mc.Geom.Join(dr.Raw, opts);
                int c2 = perLayer.OfType<Mc.PathPrim>().Count(p => p.Closed), o2 = perLayer.OfType<Mc.PathPrim>().Count(p => !p.Closed);
                check(c2 == closed && o2 == open, name + ": joined per item " + closed + " / " + open + ", per layer " + c2 + " / " + o2);
            }

            if (!Directory.Exists(mccDir)) return;
            var mcc = Directory.GetFiles(mccDir, "*.mcc").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            check(mcc.Count == 12, "the demo should have 12 emblems (" + mcc.Count + ")");
            foreach (var f in mcc)
            {
                var name = Path.GetFileNameWithoutExtension(f);
                Mc.ConvertedDrawing dr;
                try { dr = Mc.MonuCadConverter.Convert(f, opts, lib); }
                catch (Exception ex) { check(false, name + " (emblem) did not convert: " + ex.Message); continue; }
                var plan = MonuCadPlan.Make(dr, true);
                check(plan.Pieces.Count == 0 && plan.Emblems.Count == 1, name + " (emblem): 1 emblem group and no piece expected (" + plan.Emblems.Count + ", " + plan.Pieces.Count + ")");
            }
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) <= 0.01;
    }
}
