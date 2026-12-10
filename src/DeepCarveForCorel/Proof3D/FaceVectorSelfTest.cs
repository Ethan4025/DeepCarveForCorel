using System;
using System.Collections.Generic;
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
                Check(Cl(new Proof3DCarve.Facts { Engrave = EngravingTypes.SunkPanel })?.Item1 == "sunkpanel", "class: a sunk panel");
                Check(Cl(new Proof3DCarve.Facts())?.Item1 == "surface", "class: an untyped shape is the face");
                var ids = new Proof3DCarve.Ids();
                int a = ids.Of("sunkpanel", false), b = ids.Of("vcut", false), c = ids.Of("vcut", false);
                Check(a == 1 && b == 2 && c == 2 && ids.ForPage(n => 0.25).Count == 2, "class: ids in the order met, one per class");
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
                Check(!t.Spend(5) && t.Out && !t.CallOut, "budget: past the face's time this face stops");
                t.StartFace();
                Check(!t.Out && t.Spend(5), "budget: the next face has its own time");
                now = 1300;
                Check(!t.Spend(5) && t.CallOut, "budget: past the call's time every face stops");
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

            return fails;
        }
    }
}
