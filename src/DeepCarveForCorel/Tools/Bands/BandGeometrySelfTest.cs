using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks the band builder's pure geometry (docs\BandBuilder-Plan.md, B5 step 1; 2026-12-14) on made-up stones:
    /// tools\check-build.ps1 runs it in place of the old ShapesBand self-test. Returns the failures (empty when all is well).
    /// </summary>
    internal static class BandGeometrySelfTest
    {
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            foreach (var part in new Action<Action<bool, string>>[] { Offsets, Strips, Tiles, Mapping, Wrap, Sections })
            {
                try { part(Check); }
                catch (Exception ex) { fails.Add(part.Method.Name + " checks threw: " + ex.GetType().Name + ": " + ex.Message); }
            }
            return fails;
        }

        private static bool N(double a, double b, double eps) => Math.Abs(a - b) <= eps;
        private static string F(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ stones

        private static ShapesLine Box(double w, double h) => new ShapesLine(new[] { (0.0, 0.0), (w, 0.0), (w, h), (0.0, h) }, true);

        // a closed polygon with a point every step along its edges (as a CorelDRAW outline is read)
        private static ShapesLine Dense(IList<(double X, double Y)> corners, double step)
        {
            var pts = new List<(double, double)>();
            for (int i = 0; i < corners.Count; i++)
            {
                var a = corners[i]; var b = corners[(i + 1) % corners.Count];
                double len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                int k = Math.Max(1, (int)Math.Ceiling(len / step));
                for (int j = 0; j < k; j++) pts.Add((a.X + (b.X - a.X) * j / k, a.Y + (b.Y - a.Y) * j / k));
            }
            return new ShapesLine(pts, true);
        }

        // a 24 wide die with a serp top: 18 at the shoulders, 24 in the middle (steep right at the shoulders)
        private static ShapesLine Serp()
        {
            var pts = new List<(double, double)> { (24, 0), (0, 0) };
            for (int i = 0; i <= 800; i++) { double x = 24.0 * i / 800; pts.Add((x, 18 + 6 * Math.Sqrt(Math.Sin(Math.PI * x / 24)))); }
            return new ShapesLine(pts, true);
        }

        // a French curve top on convex sides (the owner's stone, 2026-12-08): sharp 25 degree corners at the top
        private static ShapesLine FrenchCurve()
        {
            var fc = new List<(double, double)> { (2, 0), (26, 0) };
            for (int i = 1; i < 200; i++) { double y = 24.0 * i / 200; fc.Add((26 + 2 * Math.Sin(Math.PI * y / 24), y)); }
            for (int i = 0; i <= 400; i++) { double x = 26 - 24.0 * i / 400; fc.Add((x, 24 + 9.24 * Math.Sin(Math.PI * (x - 2) / 24))); }
            for (int i = 199; i >= 1; i--) { double y = 24.0 * i / 200; fc.Add((2 - 2 * Math.Sin(Math.PI * y / 24), y)); }
            return new ShapesLine(fc, true);
        }

        // a 24 wide tablet, 12 high at its sides, with a half-round top of radius 12 (the top meets the sides upright)
        private static ShapesLine HalfRound()
        {
            var pts = new List<(double, double)> { (0, 0), (24, 0) };
            for (int i = 0; i <= 600; i++) { double a = Math.PI * i / 600; pts.Add((12 + 12 * Math.Cos(a), 12 + 12 * Math.Sin(a))); }
            return new ShapesLine(pts, true);
        }

        // a flat-topped die 24 wide, 20 high, with a narrow smooth bump (0.5 high, its tip far tighter than 1") and a
        // narrow smooth dip in its top
        private static ShapesLine BumpAndDip()
        {
            var pts = new List<(double, double)> { (24, 0), (0, 0), (0, 20) };
            for (int i = 0; i <= 4800; i++)
            {
                double x = 24.0 * i / 4800;
                pts.Add((x, 20 + 0.5 * Math.Exp(-Sq((x - 8) / 0.25)) - 0.5 * Math.Exp(-Sq((x - 16) / 0.25))));
            }
            return new ShapesLine(pts, true);
        }

        private static double Sq(double v) => v * v;

        // the least distance from a point to an open line
        private static double DistTo(ShapesLine l, (double X, double Y) p)
        {
            double best = double.MaxValue;
            for (int i = 0; i + 1 < l.P.Count; i++)
            {
                var a = l.P[i]; var b = l.P[i + 1];
                double dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
                double t = len2 < 1e-18 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2));
                double ex = a.X + dx * t - p.X, ey = a.Y + dy * t - p.Y;
                best = Math.Min(best, Math.Sqrt(ex * ex + ey * ey));
            }
            return best;
        }

        // ------------------------------------------------------------------ OffsetClean and the end directions

        private static void Offsets(Action<bool, string> Check)
        {
            var top = BandGeometry.TopLine(BumpAndDip());
            Check(top != null && N(top.P[0].X, 0, 0.02) && N(top.P[top.P.Count - 1].X, 24, 0.02), "bump and dip: the top line runs side to side");
            if (top == null) return;
            var raw = top.Offset(-1.2);
            var clean = top.OffsetClean(-1.2);
            Check(raw.SelfCrossings() > 0, "a tight bump moved in by more than its radius makes loops (the test stone is not a test)");
            Check(clean.SelfCrossings() == 0, "OffsetClean leaves no loops (" + clean.SelfCrossings() + " crossings)");
            double worst = clean.P.Where(p => p.X > 0.5 && p.X < 23.5).Select(p => DistTo(top, p)).Min();
            Check(worst >= 1.2 - 0.05, "OffsetClean keeps its distance from the top (least " + F(worst) + ")");
            // the loops stick up past the bump's tip less the offset (20.5 - 1.2); nothing of them is left
            Check(raw.P.Max(p => p.Y) > 20.5 - 1.2 + 0.05, "the raw loops stick up (the test stone is not a test)");
            Check(clean.P.Max(p => p.Y) <= 20.5 - 1.2 + 1e-3, "OffsetClean: nothing of the loops is left (highest " + F(clean.P.Max(p => p.Y)) + ")");
            // a closed line: a box moved in stays a box
            var inset = Box(10, 4).Ccw().OffsetClean(1);
            Check(inset.Closed && inset.SelfCrossings() == 0 && N(Math.Abs(inset.SignedArea), 8 * 2, 1e-6), "OffsetClean on a closed box: 8 x 2 inside");
            // a long line is quick (4000 points, plan B4)
            var wave = new ShapesLine(Enumerable.Range(0, 4001).Select(i => { double x = 40.0 * i / 4000; return (x, Math.Sin(x * 6)); }), false);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var waveClean = wave.OffsetClean(-0.6);
            sw.Stop();
            Check(waveClean.SelfCrossings() == 0, "a tight wave moved in has no loops left");
            Check(sw.ElapsedMilliseconds < 2000, "OffsetClean of 4000 points took " + sw.ElapsedMilliseconds + " ms");

            // end directions: a line ending at 45 degrees is carried on at 45 degrees (the old builder went level: a kink)
            var bent = new ShapesLine(new[] { (0.0, 0.0), (5.0, 0.0), (8.0, -3.0) }, false);
            var ext = bent.ExtendedAlongEnds((0, -3, 8, 0), 1);
            var e0 = ext.P[ext.P.Count - 2]; var e1 = ext.P[ext.P.Count - 1];
            Check(N(Math.Atan2(e1.Y - e0.Y, e1.X - e0.X) * 180 / Math.PI, -45, 0.01), "extended along its own end direction (45 down)");
            Check(e1.X > 9 || e1.Y < -4, "extended out of the box");
            var s0 = ext.P[0];
            Check(N(s0.Y, 0, 1e-9) && s0.X < -1, "the start carried on back along its start");
        }

        // ------------------------------------------------------------------ strips: flat, serp, French curve, half-round, slanted

        private static void Strips(Action<bool, string> Check)
        {
            // flat top: 1 down, 2 high
            var box = Box(24, 18);
            var flat = BandGeometry.AlongTop(box, 1, 2);
            Check(flat.Refusal == null, "flat top: " + flat.Refusal);
            if (flat.Refusal == null)
            {
                Check(N(flat.Upper.YAt(12) ?? 0, 17, 1e-6) && N(flat.Lower.YAt(12) ?? 0, 15, 1e-6), "flat top: band from 15 to 17");
                Check(!flat.Bends && N(flat.Length, 24, 1e-6), "flat top: straight, 24 long (" + F(flat.Length) + ")");
                Check(SimplePolygon(flat.Polygon), "flat top: the strip does not cross itself");
            }

            // band builder review, 2026-12-14: "On a peaked (gable) top, the band follows only one slope". A gable 18 high at
            // its sides and 24 at its peak (27 degree slopes), and a low one 20 / 24 (18 degrees): the top runs over both
            // slopes, and the band's middle is on the stone from near its left side to near its right, drawn as the
            // CorelDRAW outline is read (a point every 0.03") or with its corners only
            foreach (var (name, side) in new[] { ("gable", 18.0), ("low gable", 20.0) })
                foreach (var dense in new[] { false, true })
                {
                    var corners = new[] { (0.0, 0.0), (24.0, 0.0), (24.0, side), (12.0, 24.0), (0.0, side) };
                    var gable = dense ? Dense(corners, 0.03) : new ShapesLine(corners, true);
                    string what = name + (dense ? " (sampled)" : "");
                    var top = BandGeometry.TopLine(gable);
                    Check(top != null && top.Box().L < 0.5 && top.Box().R > 23.5 && N(top.Box().T, 24, 1e-6), what + ": the top runs over both slopes");
                    var g = BandGeometry.AlongTop(gable, 1, 2);
                    Check(g.Refusal == null, what + ": " + g.Refusal);
                    if (g.Refusal != null) continue;
                    var a = g.Middle.At(g.S0); var b = g.Middle.At(g.S1);
                    Check(a.X < 1.5 && b.X > 22.5, what + ": the band runs from side to side (" + F(a.X) + " to " + F(b.X) + ")");
                    double drop = 1 / Math.Cos(Math.Atan((24 - side) / 12));   // 1 in square to a slope is this far down
                    Check(N(g.Upper.YAt(12) ?? 0, 24 - drop, 0.15) && N(g.Upper.YAt(6) ?? 0, (side + 24) / 2 - drop, 0.05) && N(g.Upper.YAt(18) ?? 0, (side + 24) / 2 - drop, 0.05),
                          what + ": 1 in from both slopes (" + F(g.Upper.YAt(6) ?? 0) + ", " + F(g.Upper.YAt(12) ?? 0) + ", " + F(g.Upper.YAt(18) ?? 0) + ")");
                }
            // a flat top with 45 degree chamfered corners is not a peak: the top stays the flat part (as before)
            var chamfer = BandGeometry.TopLine(new ShapesLine(new[] { (0.0, 0.0), (24.0, 0.0), (24.0, 16.0), (22.0, 18.0), (2.0, 18.0), (0.0, 16.0) }, true));
            Check(chamfer != null && N(chamfer.Box().L, 2, 1e-6) && N(chamfer.Box().R, 22, 1e-6), "chamfered corners: the top is the flat part only");

            // serp top: even height all along, no loops, reaches both sides
            var serp = Serp();
            var sb = BandGeometry.AlongTop(serp, 0.5, 1.5);
            Check(sb.Refusal == null, "serp top: " + sb.Refusal);
            if (sb.Refusal == null)
            {
                Check(sb.Bends, "serp top: the band bends");
                Check(sb.Upper.SelfCrossings() == 0 && sb.Lower.SelfCrossings() == 0 && SimplePolygon(sb.Polygon), "serp top: no loops in the strip");
                var top = BandGeometry.TopLine(serp);
                double worst = 0;
                for (double x = 3; x <= 21; x += 0.5)
                {
                    var p = (x, sb.Lower.YAt(x) ?? double.NaN);
                    worst = Math.Max(worst, Math.Abs(DistTo(top, p) - 2.0));
                }
                Check(worst < 0.02, "serp top: the lower line keeps 2 from the top (off by " + F(worst) + ")");
                var a = sb.Middle.At(sb.S0); var b = sb.Middle.At(sb.S1);
                Check(a.X < 0.6 && b.X > 23.4, "serp top: the band's middle reaches both sides (" + F(a.X) + " to " + F(b.X) + ")");
            }

            // French curve on convex sides: the band stays on the top and reaches its two corners
            var fc = FrenchCurve();
            var fb = BandGeometry.AlongTop(fc, 0.5, 1.5);
            Check(fb.Refusal == null, "French curve: " + fb.Refusal);
            if (fb.Refusal == null)
            {
                var a = fb.Middle.At(fb.S0); var b = fb.Middle.At(fb.S1);
                Check(a.X < 2.5 && b.X > 25.5 && a.Y > 20 && b.Y > 20, "French curve: the band runs corner to corner on the top (" + F(a.X) + "," + F(a.Y) + " to " + F(b.X) + "," + F(b.Y) + ")");
                Check(SimplePolygon(fb.Polygon), "French curve: the strip does not cross itself");
            }

            // half-round: the top line stops at 60 degrees and carries on straight along its end direction (no kink, no
            // level run at the shoulder)
            var hr = HalfRound();
            var hb = BandGeometry.AlongTop(hr, 0.5, 1);
            Check(hb.Refusal == null, "half-round: " + hb.Refusal);
            if (hb.Refusal == null)
            {
                var top = BandGeometry.TopLine(hr);
                double steep = Math.Max(Math.Abs(top.Direction(0, 0.1).TY), Math.Abs(top.Direction(top.Length, 0.1).TY));
                Check(steep <= Math.Sin(61 * Math.PI / 180) && steep >= Math.Sin(55 * Math.PI / 180), "half-round: the top line ends near 60 degrees (" + F(Math.Asin(steep) * 180 / Math.PI) + ")");
                // the carried-on piece runs the same way as the line just before it
                var u = hb.Upper; int k = u.P.Count;
                var d1 = Dir(u.P[k - 3], u.P[k - 2]); var d2 = Dir(u.P[k - 2], u.P[k - 1]);
                double turn = Math.Abs(Math.Atan2(d1.X * d2.Y - d1.Y * d2.X, d1.X * d2.X + d1.Y * d2.Y)) * 180 / Math.PI;
                Check(turn < 3, "half-round: no kink where the band carries on past the shoulder (" + F(turn) + " degrees)");
                Check(d2.Y < -0.5, "half-round: it carries on downward, not level");
                Check(SimplePolygon(hb.Polygon), "half-round: the strip does not cross itself");
            }

            // a narrow bump and dip in the top tighter than the offset: no loops
            var bd = BandGeometry.AlongTop(BumpAndDip(), 1, 1);
            Check(bd.Refusal == null && bd.Upper.SelfCrossings() == 0 && bd.Lower.SelfCrossings() == 0 && SimplePolygon(bd.Polygon), "tight bump and dip: no loops in the strip");

            // straight across on slanted sides: the strip runs past both sides; the band's own length is where it crosses
            var taper = new ShapesLine(new[] { (0.0, 0.0), (24.0, 0.0), (24.0, 24.0), (4.0, 24.0) }, true);
            var st = BandGeometry.Straight(taper, 11, 2);
            Check(st.Refusal == null && !st.Bends, "straight on a taper: " + st.Refusal);
            if (st.Refusal == null)
            {
                Check(st.Polygon.Min(p => p.X) < 0 && st.Polygon.Max(p => p.X) > 24 && N(st.Polygon.Min(p => p.Y), 11, 1e-9) && N(st.Polygon.Max(p => p.Y), 13, 1e-9),
                      "straight: the strip from 11 to 13, past both sides");
                Check(N(st.Middle.At(st.S0).X, 2, 1e-6) && N(st.Middle.At(st.S1).X, 24, 1e-6), "straight on a taper: the band from x 2 to 24 at its middle");
            }
            Check(BandGeometry.Straight(box, 17, 2).Refusal != null, "straight: above the stone is refused");
            Check(BandGeometry.AlongTop(box, 10, 9).Refusal != null, "along the top: taller than the stone is refused");
        }

        private static (double X, double Y) Dir((double X, double Y) a, (double X, double Y) b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
            return (dx / l, dy / l);
        }

        private static bool SimplePolygon(List<(double X, double Y)> poly) => poly != null && new ShapesLine(poly, true).SelfCrossings() == 0;

        // ------------------------------------------------------------------ the repeat plan

        private static void Tiles(Action<bool, string> Check)
        {
            var o = new BandGeometry.TileOptions { Width = 3 };
            var p = BandGeometry.PlanTiles(24, o);
            Check(p.Refusal == null && p.Count == 8 && N(p.Stretch, 0, 1e-12) && N(p.Tiles[7].S1, 24, 1e-9), "whole: 8 sections of 3 in 24");
            p = BandGeometry.PlanTiles(25, o);
            Check(p.Count == 8 && N(p.Stretch, 25.0 / 24 - 1, 1e-9) && N(p.Tiles[0].S0, 0, 1e-12) && N(p.Tiles[7].S1, 25, 1e-9), "whole: 8 sections stretched to fill 25");
            Check(p.Summary == "8 sections, stretched 4.2%", "whole: the summary says the stretch (" + p.Summary + ")");
            p = BandGeometry.PlanTiles(22.6, o);
            Check(p.Count == 8 && p.Stretch < 0 && p.Summary.Contains("squeezed"), "whole: 8 sections squeezed into 22.6 (" + p.Summary + ")");
            // a gap: 8 sections and 7 gaps fill 24 exactly
            p = BandGeometry.PlanTiles(24, new BandGeometry.TileOptions { Width = 2.5, Gap = 0.5 });
            double k = 24 / (8 * 2.5 + 7 * 0.5);
            Check(p.Count == 8 && N(p.Tiles[1].S0 - p.Tiles[0].S1, 0.5 * k, 1e-9) && N(p.Tiles[7].S1, 24, 1e-9), "whole with a gap: 8 sections, 7 gaps");

            // exact size: centred on the middle, the end ones cut
            p = BandGeometry.PlanTiles(10, new BandGeometry.TileOptions { Width = 3, Whole = false });
            Check(p.Count == 5 && p.Tiles.Any(t => N(t.S0, 3.5, 1e-9) && N(t.S1, 6.5, 1e-9)) && p.Tiles.Count(t => t.Clipped) == 2 && N(p.Stretch, 0, 0),
                  "exact: a section on the middle, cut ones at the ends (" + p.Count + ")");
            Check(p.Summary.Contains("exact size"), "exact: the summary says so");

            // centre piece: halves fitted round it, the left the mirror image of the right
            p = BandGeometry.PlanTiles(24, new BandGeometry.TileOptions { Width = 3, Centre = 2, Mirror = true });
            Check(p.Refusal == null && p.Centre != null && N(p.Centre.Value.S0, 11, 1e-9) && N(p.Centre.Value.S1, 13, 1e-9), "centre piece in the middle, 11 to 13");
            Check(p.Count % 2 == 0 && Symmetric(p, 24), "centre piece: the two halves are mirror images");
            Check(p.Tiles.All(t => t.S1 <= 11 + 1e-9 || t.S0 >= 13 - 1e-9), "centre piece: no section over it");
            Check(p.Tiles.All(t => t.Mirrored == (t.S1 <= 12)), "mirror: the left half's sections are flipped, the right half's not");
            Check(N(p.Tiles.Min(t => t.S0), 0, 1e-9) && N(p.Tiles.Max(t => t.S1), 24, 1e-9), "centre piece: whole sections to both ends");
            var noMirror = BandGeometry.PlanTiles(24, new BandGeometry.TileOptions { Width = 3, Centre = 2 });
            Check(noMirror.Tiles.All(t => !t.Mirrored) && Symmetric(noMirror, 24), "centre piece without mirror: placed alike, none flipped");
            // mirror with no centre piece: the halves meet in the middle (half a gap each side)
            p = BandGeometry.PlanTiles(24, new BandGeometry.TileOptions { Width = 3, Gap = 0.4, Mirror = true });
            Check(p.Refusal == null && Symmetric(p, 24) && p.Tiles.Any(t => N(t.S0, 12.2, 1e-9)) && p.Tiles.Any(t => N(t.S1, 11.8, 1e-9)), "mirror: halves meet at the middle, half a gap each side");
            // exact size with a centre piece: from the middle out, cut at the ends
            p = BandGeometry.PlanTiles(21, new BandGeometry.TileOptions { Width = 3, Whole = false, Centre = 2 });
            Check(p.Refusal == null && Symmetric(p, 21) && p.Tiles.Any(t => N(t.S0, 11.5, 1e-9)) && p.Tiles.Count(t => t.Clipped) == 2, "exact with a centre piece: out from it, ends cut");

            Check(BandGeometry.PlanTiles(1, o).Refusal != null, "too short a band is refused");
            Check(BandGeometry.PlanTiles(24, new BandGeometry.TileOptions { Width = 3, Centre = 23 }).Refusal != null, "a centre piece filling the band is refused");
            Check(BandGeometry.PlanTiles(100000, new BandGeometry.TileOptions { Width = 0.01 }).Refusal != null, "too many sections is refused");

            // a closed ring: n sections and n gaps right round, one centred on the anchor
            var r = BandGeometry.PlanRing(64, 4, new BandGeometry.TileOptions { Width = 3 });
            Check(r.Refusal == null && r.Count == 21 && N(r.Stretch, 64.0 / 63 - 1, 1e-9), "ring: 21 sections round 64");
            Check(r.Tiles.Any(t => N((t.S0 + t.S1) / 2, 4, 1e-9)), "ring: a section centred on the end's middle");
            Check(N(r.Tiles[20].S1 + (r.Tiles[1].S0 - r.Tiles[0].S1), r.Tiles[0].S0 + 64, 1e-9), "ring: the last section meets the first round the ring");
            var re = BandGeometry.PlanRing(64, 4, new BandGeometry.TileOptions { Width = 3, Whole = false });
            Check(re.Refusal == null && re.Tiles.Where(t => t.CutLo != null).All(t => N(t.CutLo.Value, -28, 1e-9) && N(t.CutHi.Value, 36, 1e-9)) && re.Tiles.Count(t => t.CutLo != null) == 2,
                  "ring at exact size: the two sections where the ends meet are cut there");

            // band builder review, 2026-12-14: whole sections round a ring with a mirror or a centre piece keep a gap where the
            // two halves meet (opposite the anchor), the same gap as at the middle; they met with none before
            foreach (var (c, mirror, what) in new[] { (0.0, true, "mirror"), (2.0, false, "centre piece"), (2.0, true, "centre piece and mirror") })
            {
                var m = BandGeometry.PlanRing(64, 4, new BandGeometry.TileOptions { Width = 3, Gap = 0.5, Centre = c, Mirror = mirror });
                Check(m.Refusal == null && m.Count > 0, "ring with a " + what + ": laid out (" + m.Refusal + ")");
                if (m.Refusal != null || m.Count == 0) continue;
                var sorted = m.Tiles.OrderBy(t => t.S0).ToList();
                double meet = sorted[0].S0 + 64 - sorted[sorted.Count - 1].S1;
                Check(N(meet, 0.5, 1e-9), "ring with a " + what + ": a 0.5 gap where the halves meet (" + meet + ")");
                Check(m.Tiles.All(t => t.CutLo == null), "ring with a " + what + ", whole: nothing cut");
                if (c > 0) Check(m.Centre != null && N(m.Centre.Value.S0, 3, 1e-9) && N(m.Centre.Value.S1, 5, 1e-9), "ring with a " + what + ": the centre piece on the anchor");
                else Check(sorted.Any(t => N(t.S1, 3.75, 1e-9)) && sorted.Any(t => N(t.S0, 4.25, 1e-9)), "ring with a mirror: half a gap each side of the anchor");
            }
            var noGap = BandGeometry.PlanRing(64, 4, new BandGeometry.TileOptions { Width = 3, Mirror = true });
            Check(noGap.Refusal == null && N(noGap.Tiles.Min(t => t.S0) + 64, noGap.Tiles.Max(t => t.S1), 1e-9), "ring with a mirror and no gap: the halves meet");

            // band builder review, 2026-12-14: an off-centre middle (a part-way wrap centred on its end face): each side fitted
            // out on its own, the centre piece on the middle given
            var around = BandGeometry.PlanAround(14, 4, new BandGeometry.TileOptions { Width = 2, Centre = 2 });
            Check(around.Refusal == null && around.Centre != null && N(around.Centre.Value.S0, 13, 1e-9) && N(around.Centre.Value.S1, 15, 1e-9),
                  "around: the centre piece on the middle given, not the run's (" + around.Refusal + ")");
            if (around.Refusal == null)
            {
                Check(N(around.Tiles.Min(t => t.S0), 0, 1e-9) && N(around.Tiles.Max(t => t.S1), 18, 1e-9), "around, whole: the sections fill both sides to the ends");
                Check(around.Tiles.Count(t => t.S0 >= 15 - 1e-9) == 2 && around.Tiles.Count(t => t.S1 <= 13 + 1e-9) == 6, "around: 2 sections on the short side, 6 on the long");
            }
            Check(BandGeometry.PlanAround(12, 12, new BandGeometry.TileOptions { Width = 3, Centre = 2, Mirror = true }).Tiles.Select(t => (t.S0, t.S1))
                  .SequenceEqual(BandGeometry.PlanTiles(24, new BandGeometry.TileOptions { Width = 3, Centre = 2, Mirror = true }).Tiles.Select(t => (t.S0, t.S1))),
                  "around the middle is the same as the open run's halves");
        }

        private static bool Symmetric(BandGeometry.TilePlan p, double len)
        {
            foreach (var t in p.Tiles)
                if (!p.Tiles.Any(q => N(q.S0, len - t.S1, 1e-9) && N(q.S1, len - t.S0, 1e-9))) return false;
            return true;
        }

        // ------------------------------------------------------------------ mapping the section onto the band

        private static void Mapping(Action<bool, string> Check)
        {
            // a section 3 x 1: a line across its middle and a bezier
            var art = new BandGeometry.Art { W = 3, H = 1 };
            var item = new BandGeometry.ArtItem { Style = BandGeometry.StyleKey("#000000", 0, null), Filled = true };
            var line = new BandGeometry.Sub();
            line.Segs.Add(BandGeometry.Seg.Line(0, 0.5, 3, 0.5));
            item.Subs.Add(line);
            var curve = new BandGeometry.Sub();
            curve.Segs.Add(BandGeometry.Seg.Bezier(0, 0, 1, 1, 2, 1, 3, 0));
            item.Subs.Add(curve);
            art.Items.Add(item);

            // straight band: an exact stretch and move; lines stay lines, beziers stay beziers
            var straight = BandGeometry.Straight(Box(24, 18), 4, 2);
            var plan = BandGeometry.PlanTiles(straight.Length, new BandGeometry.TileOptions { Width = 3 });
            var mapped = BandGeometry.MapArt(art, plan.Tiles.Select(t => new BandGeometry.Tile { S0 = t.S0 + straight.S0, S1 = t.S1 + straight.S0, Mirrored = t.Mirrored }),
                (a, b) => BandGeometry.AlongLine(straight.Middle, a, b, straight.Height), !straight.Bends, 0.25);
            var subs = mapped[item.Style];
            Check(subs.Count == 16, "straight: 8 sections of 2 shapes (" + subs.Count + ")");
            Check(subs[0].Segs.Count == 1 && !subs[0].Segs[0].Curve && N(subs[0].Segs[0].X0, 0, 1e-9) && N(subs[0].Segs[0].Y0, 5, 1e-9) && N(subs[0].Segs[0].X1, 3, 1e-9),
                  "straight: the middle line lies along the band's middle, still a line");
            var bz = subs[1].Segs[0];
            Check(subs[1].Segs.Count == 1 && bz.Curve && N(bz.C1X, 1, 1e-9) && N(bz.C1Y, 6, 1e-9) && N(bz.Y1, 4, 1e-9), "straight: the bezier keeps its handles, moved and stretched");
            var mid = BandGeometry.PointOn(bz, 0.5);
            Check(N(mid.X, 1.5, 1e-9) && N(mid.Y, 4 + 2 * 0.75, 1e-9), "straight: a point on the bezier maps exactly");

            // mirrored: u runs right to left
            var mirrored = BandGeometry.MapArt(art, new[] { new BandGeometry.Tile { S0 = 1, S1 = 4, Mirrored = true } },
                (a, b) => BandGeometry.AlongLine(straight.Middle, a, b, straight.Height), true, 0.25)[item.Style];
            Check(N(mirrored[0].Segs[0].X0, 3, 1e-9) && N(mirrored[0].Segs[0].X1, 0, 1e-9), "mirrored: the section is flipped end for end");

            // along an arc: the straight middle line is bent (beziers), and stays on the arc's middle
            var arc = new ShapesLine(Enumerable.Range(0, 401).Select(i => { double t = Math.PI * i / 400; return (10 * Math.Cos(Math.PI - t), 10 * Math.Sin(t)); }), false);
            var bent = BandGeometry.MapArt(art, new[] { new BandGeometry.Tile { S0 = arc.Length / 2 - 1.5, S1 = arc.Length / 2 + 1.5 } },
                (a, b) => BandGeometry.AlongLine(arc, a, b, 1), false, 0.25)[item.Style];
            Check(bent[0].Segs.Count >= 8 && bent[0].Segs.All(g => g.Curve), "bent: the section's straight line is cut into beziers");
            double off = bent[0].Segs.Select(g => BandGeometry.PointOn(g, 0.5)).Max(q => Math.Abs(Math.Sqrt(q.X * q.X + q.Y * q.Y) - 10));
            Check(off < 0.01, "bent: the middle line follows the arc (off by " + F(off) + ")");
            bool joined = true;
            for (int i = 1; i < bent[0].Segs.Count; i++) joined &= N(bent[0].Segs[i].X0, bent[0].Segs[i - 1].X1, 1e-12) && N(bent[0].Segs[i].Y0, bent[0].Segs[i - 1].Y1, 1e-12);
            Check(joined, "bent: the pieces join end to end");

            // upright map (a wrapped band): across is straight up from the middle height at t
            var up = BandGeometry.Upright(t => 10 + t, 0, 4, 2);
            var q0 = up(0.5, 1); var q1 = up(0.5, 0);
            Check(N(q0.X, 2, 1e-12) && N(q0.Y, 13, 1e-12) && N(q1.X, 2, 1e-12) && N(q1.Y, 11, 1e-12), "upright map: across is straight up");
            Check(BandGeometry.StyleKey(null, 0.0201, "#ff0000") == "f:none|o:0.0201:#ff0000" && BandGeometry.StyleKey("#000000", 0, "#ff0000") == "f:#000000|o:none", "style keys");
        }

        // ------------------------------------------------------------------ end bands that wrap

        private static void Wrap(Action<bool, string> Check)
        {
            const double L = 36, W = 8;
            var ring = BandGeometry.StandardRing("p1", L, W);

            // right end, part way: 4 on to the front, 3 on to the back
            var r = BandGeometry.Unroll(ring, "p1.right", 4, 3, false);
            Check(r.Refusal == null && r.Parts.Count == 3, "right end part way: three pieces (" + r.Refusal + ")");
            if (r.Refusal == null && r.Parts.Count == 3)
            {
                var f = r.Parts[0]; var e = r.Parts[1]; var b = r.Parts[2];
                Check(f.Key == "p1.front" && N(f.X0, 32, 1e-9) && N(f.X1, 36, 1e-9) && !f.OpenLeft && f.OpenRight && f.Role == "front",
                      "right end: on the front from 32 to 36, its right border open (" + f.Key + " " + F(f.X0) + "-" + F(f.X1) + ")");
                Check(e.Key == "p1.right" && N(e.X0, 0, 1e-9) && N(e.X1, W, 1e-9) && e.OpenLeft && e.OpenRight && e.Role == "end", "right end: the whole end, both borders open");
                Check(b.Key == "p1.back" && N(b.X0, 0, 1e-9) && N(b.X1, 3, 1e-9) && b.OpenLeft && !b.OpenRight && b.Role == "back", "right end: on the back from 0 to 3 (the right end is at the back's left)");
                Check(N(r.Start, -4, 1e-9) && N(r.End, W + 3, 1e-9), "right end: the band runs from -4 to 11 round the ring");
                var at = r.Locate(-1);
                Check(at != null && at.Value.Part.Key == "p1.front" && N(at.Value.X, 35, 1e-9), "right end: 1 before the corner is the front at 35");
                Check(r.Locate(W + 3.5) == null, "right end: past the band's end is off it");
            }

            // left end, part way: the back comes before it (the back arris at its left), the front after it
            var l = BandGeometry.Unroll(ring, "p1.left", 4, 3, false);
            Check(l.Refusal == null && l.Parts.Count == 3 && l.Parts[0].Key == "p1.back" && N(l.Parts[0].X0, 32, 1e-9) && N(l.Parts[0].X1, 36, 1e-9)
                  && l.Parts[2].Key == "p1.front" && N(l.Parts[2].X0, 0, 1e-9) && N(l.Parts[2].X1, 3, 1e-9),
                  "left end part way: on the back from 32 to 36, on the front from 0 to 3");

            // all the way: the closed ring round the tablet (owner, 2026-12-14)
            var full = BandGeometry.Unroll(ring, "p1.right", 0, 0, true);
            Check(full.Refusal == null && full.Parts.Count == 4 && N(full.Perimeter, 2 * L + 2 * W, 1e-9) && full.Parts.All(p => p.OpenLeft && p.OpenRight && N(p.X0, 0, 1e-9)),
                  "all the way: four whole faces, every border open");
            Check(full.Parts.Select(p => p.Key).SequenceEqual(new[] { "p1.right", "p1.back", "p1.left", "p1.front" }), "all the way: round from the right end over the back, the left end and the front");
            Check(full.Parts[2].Role == "far end", "all the way: the other end is the far end");
            var wrapAt = full.Locate(-2);
            Check(wrapAt != null && wrapAt.Value.Part.Key == "p1.front" && N(wrapAt.Value.X, L - 2, 1e-9), "all the way: before 0 is the end of the front");
            // sections fitted round the ring reach every face; a section over the front/right corner shows on both
            var tiles = BandGeometry.PlanRing(full.Perimeter, full.Anchor, new BandGeometry.TileOptions { Width = 3 });
            var onFront = full.TilesOn(full.Parts[3], tiles.Tiles, 0);
            var onEnd = full.TilesOn(full.Parts[0], tiles.Tiles, 0);
            Check(onFront.Count > 0 && onEnd.Count > 0, "all the way: sections on the front and on the end");
            // the last section runs past the ring's end (88) over the front/right corner: on the front as it is, on the end a
            // whole turn back (shift -88), so the pattern runs round the corner with no break
            var corner = tiles.Tiles.Where(t => t.S0 < full.Perimeter && t.S1 > full.Perimeter).ToList();
            Check(corner.Count == 1 && onFront.Any(x => x.Tile.S0 == corner[0].S0 && N(x.Shift, -full.Parts[3].FaceT, 1e-9))
                  && onEnd.Any(x => x.Tile.S0 == corner[0].S0 && N(x.Shift, -full.Perimeter, 1e-9)),
                  "all the way: the section over the front/right corner shows on both, a whole turn apart");

            // an edge strip page between the front and the right end is crossed whole
            var withEdge = new List<BandGeometry.RingFace>(ring);
            withEdge.Insert(1, new BandGeometry.RingFace { Key = "p1.edge-fr", Width = 0.5, Edge = true });
            var re = BandGeometry.Unroll(withEdge, "p1.right", 4, 3, false);
            Check(re.Parts.Count == 4 && re.Parts[1].Key == "p1.edge-fr" && N(re.Parts[1].X1 - re.Parts[1].X0, 0.5, 1e-9) && N(re.Parts[0].X0, 32, 1e-9) && N(re.Start, -4.5, 1e-9),
                  "edge strip: crossed whole, then 4 on to the front");
            Check(BandGeometry.Unroll(ring, "p1.top", 1, 1, false).Refusal != null, "an end that is not round the stone is refused");

            // along the top round the corner: the front is level at 30; the right end has a half-round top from 30 at its
            // arrises up to 34 in its middle. Offset upright, the band's heights match exactly at the corner.
            var tops = new Dictionary<string, ShapesLine>
            {
                ["p1.front"] = new ShapesLine(new[] { (0.0, 30.0), (L, 30.0) }, false),
                ["p1.right"] = new ShapesLine(Enumerable.Range(0, 201).Select(i => { double x = W * i / 200; return (x, 30 + 4 * Math.Sin(Math.PI * x / W)); }), false),
                ["p1.back"] = new ShapesLine(new[] { (0.0, 30.0), (L, 30.0) }, false),
            };
            var topAt = BandGeometry.RingTop(r, tops);
            Check(topAt != null, "ring top: read from every face on the band");
            if (topAt != null)
            {
                Check(N(topAt(-0.001), 30, 1e-6) && N(topAt(0.001), 30, 0.01) && N(topAt(W / 2), 34, 1e-6), "ring top: level on the front, round over the end");
                var sf = BandGeometry.RingStrip(r.Parts[0], topAt, 1, 0, 2, 0);
                var se = BandGeometry.RingStrip(r.Parts[1], topAt, 1, 0, 2, 0);
                // the front's right edge (page x 36) and the end's left edge (page x 0): same heights
                var fr = sf.Where(p => N(p.X, L, 1e-9)).Select(p => p.Y).OrderBy(y => y).ToList();
                var el = se.Where(p => N(p.X, 0, 1e-9)).Select(p => p.Y).OrderBy(y => y).ToList();
                Check(fr.Count == 2 && el.Count == 2 && N(fr[0], el[0], 1e-9) && N(fr[1], el[1], 1e-9) && N(fr[1], 29, 1e-9) && N(fr[0], 27, 1e-9),
                      "ring strip: the band is 27 to 29 on both sides of the corner");
                Check(N(se.Max(p => p.Y), 33, 1e-3), "ring strip: over the end it follows the top, 1 down");
                var past = BandGeometry.RingStrip(r.Parts[1], topAt, 1, 0, 2, 0.5);
                Check(N(past.Min(p => p.X), -0.5, 1e-9) && N(past.Max(p => p.X), W + 0.5, 1e-9), "ring strip: runs past the open borders for the arris to cut");
                var closedEnd = BandGeometry.RingStrip(r.Parts[0], topAt, 1, 0, 2, 0.5);
                Check(N(closedEnd.Min(p => p.X), 32, 1e-9) && N(closedEnd.Max(p => p.X), L + 0.5, 1e-9), "ring strip: stops exactly where a part-way band ends");
            }
            var straight = BandGeometry.RingStrip(r.Parts[2], null, 0, 6, 2, 0.5);
            Check(N(straight.Min(p => p.Y), 6, 1e-12) && N(straight.Max(p => p.Y), 8, 1e-12) && N(straight.Min(p => p.X), -0.5, 1e-12) && N(straight.Max(p => p.X), 3, 1e-12),
                  "ring strip straight: 6 to 8 up from the stone's bottom on the back, 0 to 3 (open on its left)");
        }

        // ------------------------------------------------------------------ the section frame (pure parts of BandSection)

        private static void Sections(Action<bool, string> Check)
        {
            var frame = (X: 10.0, Y: 5.0, W: 3.0, H: 1.0);
            Check(BandSection.Belongs(frame, (10.2, 5.1, 1, 0.8)), "a leaf inside the frame is part of the section");
            Check(BandSection.Belongs(frame, (9.7, 5.0, 3.6, 1.0)), "a vine running a little past both ends of the frame is part of it");
            Check(!BandSection.Belongs(frame, (14, 5, 2, 1)), "a note beside the frame is not");
            Check(!BandSection.Belongs(frame, (8, 3, 8, 6)), "a stone behind the frame is not");
            Check(!BandSection.Belongs(frame, (10.5, 6.2, 1, 0.5)), "lettering above the frame is not");
            var rec = BandSection.Record.Parse(new BandSection.Record { Id = "abc", Kind = "centre", W = 2, H = 1.5 }.ToJson());
            Check(rec != null && rec.Id == "abc" && rec.Kind == "centre" && N(rec.W, 2, 1e-12) && N(rec.H, 1.5, 1e-12) && rec.V == 1, "section frame record round trip");
            Check(BandSection.Record.Parse("not json") == null && BandSection.Record.Parse("{\"v\":1}") == null, "a broken frame record is not read");
        }
    }
}
