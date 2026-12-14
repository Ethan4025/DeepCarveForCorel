using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks the wrapped end bands' pure layout (docs\BandBuilder-Plan.md, B5 step 8; 2026-12-14): the ring from the face
    /// pages, part way and the full ring round the tablet (owner, 2026-12-14), the refusals (no face page, Rock Pitch), the
    /// pieces' records and their open borders (plan B5 step 9). tools\check-build.ps1 runs it. What only CorelDRAW can do
    /// (cutting each piece to its face outline, the pages in front) is checked inside CorelDRAW.
    /// </summary>
    internal static class BandRingSelfTest
    {
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            foreach (var part in new Action<Action<bool, string>>[] { Keys, Rings, PartWay, FullRing, Corners, Refusals, Records, Window })
            {
                try { part(Check); }
                catch (Exception ex) { fails.Add(part.Method.Name + " checks threw: " + ex.GetType().Name + ": " + ex.Message); }
            }
            return fails;
        }

        private static bool N(double a, double b, double eps) => Math.Abs(a - b) <= eps;

        private const double L = 36, W = 8, H = 30;

        private static ShapesLine Rect(double w, double h) => new ShapesLine(new[] { (0.0, 0.0), (w, 0.0), (w, h), (0.0, h) }, true);

        private static BandRing.Face Face(string key, double w, double h, bool rock = false) =>
            new BandRing.Face { Key = key, W = w, H = h, Rock = rock, Outline = Rect(w, h) };

        // a 36 x 30 tablet, 8 thick: its four faces
        private static BandRing.Input Tablet(string end, bool rightRock = false, params string[] leaveOut)
        {
            var inp = new BandRing.Input { EndKey = end };
            foreach (var f in new[] { Face("p1.front", L, H), Face("p1.right", W, H, rightRock), Face("p1.back", L, H), Face("p1.left", W, H) })
                if (!leaveOut.Contains(f.Key)) inp.Faces.Add(f);
            return inp;
        }

        private static BandRecord Rec(string end, double front, double back, bool all, bool straight = true)
        {
            return new BandRecord
            {
                Id = "b1", Place = straight ? "straight" : "top", Y = 6, Offset = 1, Height = 2,
                Wrap = new BandRecord.WrapRef { EndKey = end, Front = front, Back = back, All = all }, Part = "end"
            };
        }

        // one section: a 1 x 0.5 square in a 2 x 1 frame
        private static BandGeometry.Art Square()
        {
            var art = new BandGeometry.Art { W = 2, H = 1 };
            var item = new BandGeometry.ArtItem { Style = BandGeometry.StyleKey("#000000", 0, null), Filled = true };
            var sub = new BandGeometry.Sub { Closed = true };
            sub.Segs.Add(BandGeometry.Seg.Line(0.5, 0.25, 1.5, 0.25));
            sub.Segs.Add(BandGeometry.Seg.Line(1.5, 0.25, 1.5, 0.75));
            sub.Segs.Add(BandGeometry.Seg.Line(1.5, 0.75, 0.5, 0.75));
            sub.Segs.Add(BandGeometry.Seg.Line(0.5, 0.75, 0.5, 0.25));
            item.Subs.Add(sub);
            art.Items.Add(item);
            return art;
        }

        private static BandRecord Patterned(BandRecord r, string fit = "whole")
        {
            r.Fill = "pattern";
            r.Pattern = new BandRecord.PatternRef { SectionId = "s1", Fit = fit };
            return r;
        }

        // ------------------------------------------------------------------ keys

        private static void Keys(Action<bool, string> Check)
        {
            Check(BandRing.Split("main.right") == ("main", "right") && BandRing.Split("nodot") == (null, null), "face keys split at the first dot");
            Check(BandRing.IsEnd("main.right") && BandRing.IsEnd("p2.left") && !BandRing.IsEnd("main.front") && !BandRing.IsEnd(null), "the ends are .right and .left");
            Check(BandRing.IsEdgeBetween("p1.e_front~right", "p1", "front", "right") && BandRing.IsEdgeBetween("p1.e_right~front", "p1", "front", "right"),
                  "an upright edge between two faces, named either way round");
            Check(!BandRing.IsEdgeBetween("p1.e_front~right#2", "p1", "front", "right") && !BandRing.IsEdgeBetween("p2.e_front~right", "p1", "front", "right")
                  && !BandRing.IsEdgeBetween("p1.e_front~top", "p1", "front", "right"), "a segment page, another part's edge or another edge is not");
            Check(BandRing.Distances("p1.right", 4, 3) == (4, 3) && BandRing.Distances("p1.left", 4, 3) == (3, 4),
                  "a right end has the front before it; a left end the back");
        }

        private static void Rings(Action<bool, string> Check)
        {
            var ring = BandRing.RingOf(Tablet("p1.right"), out var missing);
            Check(ring != null && ring.Select(f => f.Key).SequenceEqual(new[] { "p1.front", "p1.right", "p1.back", "p1.left" }) && missing.Count == 0,
                  "the ring: front, right end, back, left end");
            var noLeft = BandRing.RingOf(Tablet("p1.right", false, "p1.left"), out missing);
            Check(noLeft != null && N(noLeft[3].Width, W, 1e-12) && missing.SequenceEqual(new[] { "p1.left" }), "a face with no page takes its opposite's width and is noted");
            Check(BandRing.RingOf(Tablet("p1.right", false, "p1.left", "p1.right"), out _) == null, "both ends with no page: no ring");
            var withEdge = Tablet("p1.right");
            withEdge.Faces.Add(Face("p1.e_right~front", 0.5, H));
            var re = BandRing.RingOf(withEdge, out _);
            Check(re != null && re.Count == 5 && re[1].Key == "p1.e_right~front" && re[1].Edge && N(re[1].Width, 0.5, 1e-12), "an edge strip page goes between the front and the right end");
        }

        // ------------------------------------------------------------------ part way

        private static void PartWay(Action<bool, string> Check)
        {
            var lay = BandRing.Lay(Tablet("p1.right"), Rec("p1.right", 4, 3, false), null, null);
            Check(lay.Refusal == null && lay.Parts.Count == 3, "part way: three pieces (" + lay.Refusal + ")");
            if (lay.Refusal != null || lay.Parts.Count != 3) return;
            var f = lay.Parts[0]; var e = lay.Parts[1]; var b = lay.Parts[2];
            Check(f.Part.Key == "p1.front" && N(f.Strip.Min(p => p.X), 32, 1e-9) && N(f.Strip.Max(p => p.X), L + BandRing.Past, 1e-9),
                  "part way: on the front from 32, past the corner for the arris to cut");
            Check(N(e.Strip.Min(p => p.X), -BandRing.Past, 1e-9) && N(e.Strip.Max(p => p.X), W + BandRing.Past, 1e-9), "part way: across the whole end");
            Check(N(b.Strip.Min(p => p.X), -BandRing.Past, 1e-9) && N(b.Strip.Max(p => p.X), 3, 1e-9), "part way: 3 on to the back (the right end is at the back's left)");
            Check(lay.Parts.All(p => N(p.Strip.Min(q => q.Y), 6, 1e-12) && N(p.Strip.Max(q => q.Y), 8, 1e-12)), "straight: 6 to 8 up from the stone's bottom on every face");
            Check(lay.Summary == "Plain band, on 3 faces", "part way summary (" + lay.Summary + ")");

            // along the top: the band's edges meet at the corners (offset upright)
            var top = BandRing.Lay(Tablet("p1.right"), Rec("p1.right", 4, 3, false, false), null, null);
            Check(top.Refusal == null && top.Parts.Count == 3, "along the top: three pieces (" + top.Refusal + ")");
            if (top.Refusal == null && top.Parts.Count == 3)
                Check(top.Parts.All(p => N(p.Strip.Max(q => q.Y), H - 1, 1e-6) && N(p.Strip.Min(q => q.Y), H - 3, 1e-6)), "along the top: 1 down from a 30 top, 2 high, on every face");

            // a pattern runs on round the corners: the section over the front/right corner is on both pages
            var pat = BandRing.Lay(Tablet("p1.right"), Patterned(Rec("p1.right", 4, 3, false)), Square(), null);
            Check(pat.Refusal == null && pat.Tiles != null && pat.Tiles.Count == 8, "part way pattern: 15 long, 2 a section: 8 sections (" + pat.Refusal + " " + pat.Tiles?.Count + ")");
            if (pat.Refusal == null)
            {
                Check(pat.Parts.All(p => p.Runs.Count == 1 && p.Runs[0].Clip == null && p.Runs[0].Style.Pieces > 0), "part way pattern: one style on every page, never clipped");
                int pieces = pat.Parts.Sum(p => p.Runs[0].Style.Pieces);
                Check(pieces > pat.Tiles.Count, "part way pattern: sections over a corner are on both pages (" + pieces + " pieces of " + pat.Tiles.Count + " sections)");
                // every mapped point on the end page is in that face's frame (x from its left edge)
                var endPts = pat.Parts[1].Runs[0].Style.Layers.SelectMany(l => l).SelectMany(s => s.Segs).SelectMany(g => new[] { g.X0, g.X1 }).ToList();
                Check(endPts.Min() > -3 && endPts.Max() < W + 3, "part way pattern: the end page's sections are in its own frame");
                var y = pat.Parts.SelectMany(p => p.Runs[0].Style.Layers.SelectMany(l => l)).SelectMany(s => s.Segs).SelectMany(g => new[] { g.Y0, g.Y1 }).ToList();
                Check(N(y.Min(), 6.5, 1e-9) && N(y.Max(), 7.5, 1e-9), "part way pattern: the squares sit in the middle half of the band");
            }

            // band builder review, 2026-12-14: part way with a centre piece (or mirror) is centred on the end face's middle,
            // not on the whole run: 10 on to the front, none on to the back, from the right end (ring t -10 to 8, its middle 4)
            var withCentre = BandRing.Lay(Tablet("p1.right"), Patterned(Rec("p1.right", 10, 0, false)), Square(), Square());
            Check(withCentre.Refusal == null && withCentre.Tiles?.Centre != null && N(withCentre.Tiles.Centre.Value.S0, 3, 1e-9) && N(withCentre.Tiles.Centre.Value.S1, 5, 1e-9),
                  "part way with a centre piece: on the middle of the end (3 to 5), not the run's (" + withCentre.Refusal + " " + withCentre.Tiles?.Centre + ")");
            if (withCentre.Refusal == null)
                Check(N(withCentre.Tiles.Tiles.Min(t => t.S0), -10, 1e-9) && N(withCentre.Tiles.Tiles.Max(t => t.S1), 8, 1e-9)
                      && withCentre.Tiles.Tiles.Count(t => t.S0 >= 5 - 1e-9) == 2 && withCentre.Tiles.Tiles.Count(t => t.S1 <= 3 + 1e-9) == 6,
                      "part way with a centre piece: each side fitted out on its own (2 sections on the end's side, 6 towards the front)");
            var mirrored = Patterned(Rec("p1.right", 10, 0, false));
            mirrored.Pattern.Mirror = true;
            var mir = BandRing.Lay(Tablet("p1.right"), mirrored, Square(), null);
            Check(mir.Refusal == null && mir.Tiles.Tiles.Any(t => N(t.S1, 4, 1e-9) && t.Mirrored) && mir.Tiles.Tiles.Any(t => N(t.S0, 4, 1e-9) && !t.Mirrored),
                  "part way mirrored: the halves meet on the middle of the end (" + mir.Refusal + ")");
        }

        // ------------------------------------------------------------------ all the way round

        private static void FullRing(Action<bool, string> Check)
        {
            var lay = BandRing.Lay(Tablet("p1.right"), Patterned(Rec("p1.right", 0, 0, true)), Square(), null);
            Check(lay.Refusal == null && lay.Parts.Count == 4 && lay.Parts.All(p => p.Part.OpenLeft && p.Part.OpenRight), "full ring: four pieces, every border open (" + lay.Refusal + ")");
            if (lay.Refusal == null)
            {
                Check(lay.Tiles.Count == 44 && lay.Tiles.Tiles.All(t => t.CutLo == null), "full ring, whole: 88 round, 44 sections, none cut (" + lay.Tiles.Count + ")");
                Check(lay.Summary.EndsWith("all the way round", StringComparison.Ordinal), "full ring summary (" + lay.Summary + ")");
                Check(lay.Parts.All(p => p.Runs.All(r => r.Clip == null)), "full ring, whole: nothing clipped");
            }
            var exact = BandRing.Lay(Tablet("p1.right"), Patterned(Rec("p1.right", 0, 0, true), "exact"), Square(), null);
            Check(exact.Refusal == null, "full ring, exact: laid out (" + exact.Refusal + ")");
            if (exact.Refusal == null)
            {
                // 88 round is 44 sections exactly: try a 2.1 section, which does not go round whole
                var odd = Square(); odd.W = 2.1;
                var cut = BandRing.Lay(Tablet("p1.right"), Patterned(Rec("p1.right", 0, 0, true), "exact"), odd, null);
                Check(cut.Refusal == null && cut.Parts.Any(p => p.Runs.Any(r => r.Clip != null)), "full ring, exact: the sections where the ring's ends meet are clipped");
                // the ends meet opposite the anchor (the middle of the right end): on the left end
                if (cut.Refusal == null)
                    Check(cut.Parts.Where(p => p.Runs.Any(r => r.Clip != null)).All(p => p.Part.Key == "p1.left"), "full ring, exact: the cut is on the far end");
            }
            var plain = BandRing.Lay(Tablet("p1.left"), Rec("p1.left", 0, 0, true), null, null);
            Check(plain.Refusal == null && plain.Parts.Select(p => p.Part.Key).SequenceEqual(new[] { "p1.left", "p1.front", "p1.right", "p1.back" })
                  && plain.Parts[2].Part.Role == "far end", "full ring from the left end: round over the front, the right end (far end) and the back");
        }

        // ------------------------------------------------------------------ the heights at the corners

        // a front 24 long whose top meets its sides at height h, with the top shape given between: x from 0 to 24
        private static ShapesLine FrontWith(Func<double, double> top, int n = 2400)
        {
            var pts = new List<(double, double)> { (24, 0), (0, 0) };
            for (int i = 0; i <= n; i++) { double x = 24.0 * i / n; pts.Add((x, top(x))); }
            return new ShapesLine(pts, true);
        }

        // band builder review, 2026-12-14: "A wrapped band that follows the top does not have the same height on both sides of
        // a corner when the face's top is curved or rounded at that corner" (0.5" at an r=1 rounded corner, 1.4" on a serp,
        // 6" on a half round). Along the top, offset 1, height 2, part way 4 / 3 from the right end: the band's upper and lower
        // edges are the same height on the front's right edge and on the end's left edge.
        private static void Corners(Action<bool, string> Check)
        {
            var fronts = new (string Name, Func<double, double> Top, double Arris)[]
            {
                ("r=1 rounded corners", x => x < 1 ? 29 + Math.Sqrt(Math.Max(0, 1 - (1 - x) * (1 - x))) : x > 23 ? 29 + Math.Sqrt(Math.Max(0, 1 - (x - 23) * (x - 23))) : 30, 29),
                ("serp", x => 17 + 6 * Math.Sqrt(Math.Sin(Math.PI * x / 24)), 17),
                ("half round", x => 11 + Math.Sqrt(Math.Max(0, 144 - (x - 12) * (x - 12))), 11),
            };
            foreach (var (name, topOf, arris) in fronts)
            {
                var inp = new BandRing.Input { EndKey = "p1.right" };
                var front = FrontWith(topOf);
                inp.Faces.Add(new BandRing.Face { Key = "p1.front", W = 24, H = front.Box().T, Outline = front });
                inp.Faces.Add(new BandRing.Face { Key = "p1.right", W = W, H = arris, Outline = Rect(W, arris) });
                inp.Faces.Add(new BandRing.Face { Key = "p1.back", W = 24, H = front.Box().T, Outline = front });
                inp.Faces.Add(new BandRing.Face { Key = "p1.left", W = W, H = arris, Outline = Rect(W, arris) });
                var lay = BandRing.Lay(inp, Rec("p1.right", 4, 3, false, false), null, null);
                Check(lay.Refusal == null && lay.Parts.Count == 3, name + ": laid out (" + lay.Refusal + ")");
                if (lay.Refusal != null || lay.Parts.Count != 3) continue;
                // the front's strip at its right edge (x 24) and the end's strip at its left edge (x 0)
                double FrontAt(double x, bool upper) => Edge(lay.Parts[0].Strip, x, upper);
                double EndAt(double x, bool upper) => Edge(lay.Parts[1].Strip, x, upper);
                double fu = FrontAt(24, true), fl = FrontAt(24, false), eu = EndAt(0, true), el = EndAt(0, false);
                Check(N(fu, eu, 0.02) && N(fl, el, 0.02) && N(eu, arris - 1, 0.02),
                      name + ": the same heights both sides of the corner (front " + fu.ToString("0.###") + " / " + fl.ToString("0.###") + ", end " + eu.ToString("0.###") + " / " + el.ToString("0.###") + ")");
            }
        }

        // the height of a strip's upper (or lower) edge at page x: the strip is its upper line left to right, then its lower
        // line back
        private static double Edge(List<(double X, double Y)> strip, double x, bool upper)
        {
            int half = strip.Count / 2;
            var line = upper ? strip.Take(half).ToList() : strip.Skip(half).Reverse().ToList();
            for (int i = 0; i + 1 < line.Count; i++)
            {
                var a = line[i]; var b = line[i + 1];
                if (x < Math.Min(a.X, b.X) - 1e-9 || x > Math.Max(a.X, b.X) + 1e-9) continue;
                if (Math.Abs(b.X - a.X) < 1e-12) return a.Y;
                return a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
            }
            return double.NaN;
        }

        // ------------------------------------------------------------------ refusals

        private static void Refusals(Action<bool, string> Check)
        {
            var noBack = BandRing.Lay(Tablet("p1.right", false, "p1.back"), Rec("p1.right", 4, 3, false), null, null);
            Check(noBack.Refusal != null && noBack.Refusal.Contains("Back") && noBack.Refusal.Contains("no face page"), "no back page: said (" + noBack.Refusal + ")");
            var frontOnly = BandRing.Lay(Tablet("p1.right", false, "p1.back"), Rec("p1.right", 4, 0, false), null, null);
            Check(frontOnly.Refusal == null && frontOnly.Parts.Count == 2, "no back page, but the band does not go on to it: fine (" + frontOnly.Refusal + ")");
            var rock = BandRing.Lay(Tablet("p1.right", true), Rec("p1.right", 4, 3, false), null, null);
            Check(rock.Refusal != null && rock.Refusal.Contains("Rock Pitch") && rock.Refusal.Contains("polished or sawn"), "a Rock Pitch end: said, asks for polished or sawn (" + rock.Refusal + ")");
            var high = Rec("p1.right", 4, 3, false); high.Y = 29;
            Check(BandRing.Lay(Tablet("p1.right"), high, null, null).Refusal?.Contains("above the top") == true, "a band above the top: said");
            Check(Rec("p1.front", 4, 3, false).Refusal() != null, "a band on the front cannot wrap");
            Check(Rec("p1.right", 0, 0, false).Refusal() != null && Rec("p1.right", 0, 0, true).Refusal() == null, "part way needs a distance; all the way does not");
            Check(BandRing.Lay(Tablet("p1.right"), Patterned(Rec("p1.right", 4, 3, false)), null, null).Refusal != null, "a pattern with no section: said");
        }

        // ------------------------------------------------------------------ the window

        private static void Window(Action<bool, string> Check)
        {
            var set = new Newtonsoft.Json.Linq.JObject { ["place"] = "straight", ["y"] = 6, ["height"] = 2, ["wrap"] = "part", ["wrapFront"] = 4, ["wrapBack"] = "3" };
            var r = BandPreview.RecordFrom(set, new BandRecord.PieceRef { FaceKey = "p1.right" }, null, "p1.right");
            Check(r.Wrap != null && r.Wrap.EndKey == "p1.right" && !r.Wrap.All && r.Wrap.Front == 4 && r.Wrap.Back == 3 && r.Part == "end", "the window's wrap settings make the record's wrap");
            Check(BandPreview.RecordFrom(set, null, null, null).Wrap == null, "away from an end face page the band never wraps");
            var back = BandPreview.SettingsOf(r);
            Check((string)back["wrap"] == "part" && (double)back["wrapBack"] == 3 && (string)BandPreview.SettingsOf(Rec("p1.right", 0, 0, true))["wrap"] == "all"
                  && (string)BandPreview.SettingsOf(new BandRecord { Id = "x" })["wrap"] == "none", "the record's wrap back in the window");
            var res = BandPreview.MakeWrap(Tablet("p1.right"), r, null, null);
            Check(res.Refusal == null && res.Wrap != null && res.Svg.Contains("bwStone0") && res.Svg.Contains("bwStone2") && !res.Svg.Contains("bwStone3"),
                  "the wrapped preview shows its three faces side by side (" + res.Refusal + ")");
            var rock = BandPreview.MakeWrap(Tablet("p1.right", true), r, null, null);
            Check(rock.Refusal != null && rock.Refusal.Contains("Rock Pitch") && rock.Svg.Contains("bwStone0"), "a Rock Pitch end: the preview says so and shows the end");
            Check(BandPreview.MakeWrap(null, r, null, null).Refusal != null, "no face pages read: said");
        }

        // ------------------------------------------------------------------ the pieces' records

        private static void Records(Action<bool, string> Check)
        {
            var master = Rec("p1.right", 4, 3, false);
            var lay = BandRing.Lay(Tablet("p1.right"), master, null, null);
            if (lay.Refusal != null || lay.Parts.Count != 3) { Check(false, "records: no layout"); return; }
            var recs = lay.Parts.Select(p => BandRing.RecordFor(master, p.Part)).ToList();
            Check(recs.All(r => r.Id == "b1" && r.Wrap != null && r.Wrap.EndKey == "p1.right"), "every piece keeps the band's id and wrap");
            Check(recs.Select(r => r.Part).SequenceEqual(new[] { "front", "end", "back" }) && recs.Select(r => r.Piece.FaceKey).SequenceEqual(new[] { "p1.front", "p1.right", "p1.back" }),
                  "each piece says its part and its face page");
            Check(recs[0].Open.SequenceEqual(new[] { "right" }) && recs[1].Open.SequenceEqual(new[] { "left", "right" }) && recs[2].Open.SequenceEqual(new[] { "left" }),
                  "each piece says the borders the band carries on across");
            var back = BandRecord.Parse(recs[1].ToJson());
            Check(back != null && back.Open.Count == 2 && back.Wrap.Front == 4 && back.Part == "end", "a piece's record reads back");
            Check(BandRing.OpenSides(recs.Select(r => r.ToJson())).SequenceEqual(new[] { "left", "right" }), "the open sides of a face's bands");
            Check(BandRing.OpenSides(new[] { "{\"id\":\"x\",\"open\":[\"middle\"]}", null, "not json" }).Count == 0, "unknown words and bad records give no open side");
            Check(BandRecord.Parse("{\"id\":\"x\",\"wrap\":{\"endKey\":\"\"}}").Wrap == null, "a wrap with no end is dropped");

            // the 3D proof: a face's vector answer says its open borders, and they change its hash (its carving maps)
            var shut = Proof3D.FaceVectorPure.Payload(8, 30, null, null, null, false);
            var open = Proof3D.FaceVectorPure.Payload(8, 30, null, null, null, false, new[] { "right", "left", "left" });
            Check(shut["open"] == null && open["open"]?.ToString(Newtonsoft.Json.Formatting.None) == "[\"left\",\"right\"]", "the 3D answer says the open borders, sorted, once each");
            Check((string)shut["hash"] != (string)open["hash"], "open borders change the 3D answer's hash");
            var ids = new Proof3D.Proof3DCarve.Ids();
            ids.AddOpen(recs.Select(r => r.ToJson()));
            ids.AddOpen(new[] { recs[0].ToJson() });
            Check(ids.Open.SequenceEqual(new[] { "left", "right" }), "the carving's ids gather the open borders once");
        }
    }
}
