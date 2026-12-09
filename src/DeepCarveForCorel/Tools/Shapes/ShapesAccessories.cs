using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Vases, urns and benches as granite pieces (front elevations of our own drawing, typical sizes), and the cremation
    /// bench and sundial starter templates with their lettering areas. Drain-hole notes, dowel and mounting marks and
    /// lettering areas go on the page's "Setting notes" layer, tagged so they are printed on proofs but never plotted.
    /// Every piece carries its piece type, so it snaps onto the piece below in the stacking order.
    /// </summary>
    internal static class ShapesAccessories
    {
        private const int Polish = 30;
        private const double Hair = 0.006;
        internal const string NotesKey = "shapes.setting-notes";
        internal const string LatitudeKey = "shapes.sundial-latitude";

        private static bool NotesOn => ToolSettings.Switch(NotesKey, true);

        private static double Num(Dictionary<string, object> f, string key) => Convert.ToDouble(f[key], CultureInfo.InvariantCulture);

        private static Shape Piece(Document d, Layer layer, ShapesSketch s, string name, string role, double thick)
        {
            foreach (var p in s.Parts) if (p.Line > 0) p.Line = Hair;
            var made = s.Draw(d, layer);
            var g = ShapesDraw.Group(made, name);
            if (g != null) ShapesDraw.Piece(g, role, thick);
            return g;
        }

        // ------------------------------------------------------------------ vases and urns

        /// <summary>"Vase or urn…": a square or round vase or an urn, with its drain hole and dowel marks.</summary>
        internal static void Vase(ToolArgs a)
        {
            var kinds = new[] { "Square vase", "Round (turned) vase", "Urn" };
            var f = ToolDialogs.Form("Vase or urn", "A vase or urn as a granite piece (front view).",
                new FormField { Key = "kind", Label = "Kind", Kind = "choice", Options = kinds, Value = (int)Math.Max(0, Math.Min(2, ToolSettings.Number("shapes.vase-kind", 0))) },
                new FormField { Key = "w", Label = "Width", Kind = "length", Value = ToolSettings.Number("shapes.vase-width", 8), Min = 1, Max = 96 },
                new FormField { Key = "h", Label = "Height", Kind = "length", Value = ToolSettings.Number("shapes.vase-height", 16), Min = 1, Max = 120 },
                new FormField { Key = "t", Label = "Thickness (front to back)", Kind = "length", Value = ToolSettings.Number("shapes.vase-thickness", ToolSettings.Number("shapes.vase-width", 8)), Min = 0.5, Max = 96 },
                new FormField { Key = "notes", Label = "Add drain hole and dowel marks", Kind = "check", Value = NotesOn });
            if (f == null) return;
            int kind = Math.Max(0, Math.Min(2, Convert.ToInt32(f["kind"])));
            double W = Num(f, "w"), H = Num(f, "h"), T = Num(f, "t");
            bool notes = (bool)f["notes"];
            ToolSettings.RememberNumber("shapes.vase-kind", kind);
            ToolSettings.RememberNumber("shapes.vase-width", W);
            ToolSettings.RememberNumber("shapes.vase-height", H);
            ToolSettings.RememberNumber("shapes.vase-thickness", T);
            ToolSettings.RememberSwitch(NotesKey, notes);

            ToolKit.Run(kinds[kind], d =>
            {
                var layer = ShapesDraw.Layer(d);
                var (x, y) = ShapesDraw.Spot(d, W, H);
                double cx = x + W / 2;
                var s = ShapesSketch.At(cx, y, 1);
                switch (kind)
                {
                    case 0:
                        s.Use("Foot", Polish, 1).Rect(-0.46 * W, 0, 0.46 * W, 0.07 * H);
                        s.Use("Body", Polish, 1).Poly(-0.4 * W, 0.07 * H, 0.4 * W, 0.07 * H, 0.47 * W, 0.88 * H, -0.47 * W, 0.88 * H);
                        s.Use("Lip", Polish, 1).Rect(-0.5 * W, 0.88 * H, 0.5 * W, H);
                        break;
                    case 1:
                        s.Use("Vase", Polish, 1)
                         .M(-0.38 * W, 0).L(0.38 * W, 0).L(0.38 * W, 0.06 * H).L(0.26 * W, 0.1 * H)
                         .C(0.55 * W, 0.25 * H, 0.55 * W, 0.6 * H, 0.3 * W, 0.8 * H)
                         .C(0.28 * W, 0.86 * H, 0.38 * W, 0.92 * H, 0.45 * W, 0.95 * H).L(0.45 * W, H)
                         .L(-0.45 * W, H).L(-0.45 * W, 0.95 * H)
                         .C(-0.38 * W, 0.92 * H, -0.28 * W, 0.86 * H, -0.3 * W, 0.8 * H)
                         .C(-0.55 * W, 0.6 * H, -0.55 * W, 0.25 * H, -0.26 * W, 0.1 * H)
                         .L(-0.38 * W, 0.06 * H).Z();
                        s.Use("Rings", -1, 1, omit: true).Polyline(-0.3 * W, 0.8 * H, 0.3 * W, 0.8 * H);
                        break;
                    default:
                        s.Use("Urn", Polish, 1)
                         .M(-0.3 * W, 0).L(0.3 * W, 0).L(0.3 * W, 0.07 * H).L(0.16 * W, 0.12 * H)
                         .C(0.5 * W, 0.2 * H, 0.55 * W, 0.55 * H, 0.32 * W, 0.68 * H).L(0.36 * W, 0.72 * H)
                         .L(-0.36 * W, 0.72 * H).L(-0.32 * W, 0.68 * H)
                         .C(-0.55 * W, 0.55 * H, -0.5 * W, 0.2 * H, -0.16 * W, 0.12 * H).L(-0.3 * W, 0.07 * H).Z();
                        s.Use("Lid", Polish, 1)
                         .M(-0.38 * W, 0.72 * H).L(0.38 * W, 0.72 * H).L(0.38 * W, 0.76 * H)
                         .C(0.3 * W, 0.86 * H, 0.12 * W, 0.9 * H, 0.06 * W, 0.9 * H).L(-0.06 * W, 0.9 * H)
                         .C(-0.12 * W, 0.9 * H, -0.3 * W, 0.86 * H, -0.38 * W, 0.76 * H).Z();
                        s.Use("Knob", Polish, 1).Oval(0, 0.95 * H, 0.07 * W, 0.05 * H);
                        s.Use("Band", -1, 1, omit: true).Polyline(-0.47 * W, 0.42 * H, 0.47 * W, 0.42 * H);
                        break;
                }
                var piece = Piece(d, layer, s, kinds[kind], "vase", T);
                var all = new List<Shape> { piece };
                if (notes)
                {
                    var nl = ShapesDraw.NotesLayer(d.ActivePage);
                    double th = Math.Max(0.12, Math.Min(0.3, W * 0.03));
                    if (kind < 2)
                    {
                        all.Add(ShapesDraw.Mark(nl, cx, y, cx, y + Math.Min(1.5, H * 0.15)));
                        all.Add(ShapesDraw.Note(nl, x, y - th * 1.6, "Drain hole 1/2\" through the bottom", th));
                        all.AddRange(ShapesDraw.Dowel(nl, cx - W * 0.25, y, Math.Min(0.25, W * 0.04)));
                        all.AddRange(ShapesDraw.Dowel(nl, cx + W * 0.25, y, Math.Min(0.25, W * 0.04)));
                        all.Add(ShapesDraw.Note(nl, x, y - th * 3.2, "Set on 2 dowels 3/8\" x 3\" and setting compound", th));
                    }
                    else
                    {
                        all.AddRange(ShapesDraw.Dowel(nl, cx, y, Math.Min(0.25, W * 0.04)));
                        all.Add(ShapesDraw.Note(nl, x, y - th * 1.6, "Mount on 1 center pin 1/2\" x 4\"", th));
                        all.Add(ShapesDraw.Note(nl, x, y - th * 3.2, "Lid pinned to the body", th));
                    }
                }
                ShapesDraw.Select(d, all.Where(z => z != null));
            });
        }

        // ------------------------------------------------------------------ benches

        /// <summary>"Bench…": a seat on two legs, with dowel marks where the seat sits on the legs.</summary>
        internal static void Bench(ToolArgs a)
        {
            var f = ToolDialogs.Form("Bench", "A granite bench (front view): a seat on two legs.",
                new FormField { Key = "l", Label = "Seat length", Kind = "length", Value = ToolSettings.Number("shapes.bench-length", 48), Min = 12, Max = 240 },
                new FormField { Key = "t", Label = "Seat thickness", Kind = "length", Value = ToolSettings.Number("shapes.bench-seat", 4), Min = 1, Max = 24 },
                new FormField { Key = "h", Label = "Height to the top of the seat", Kind = "length", Value = ToolSettings.Number("shapes.bench-height", 18), Min = 6, Max = 60 },
                new FormField { Key = "depth", Label = "Seat depth (front to back)", Kind = "length", Value = ToolSettings.Number("shapes.bench-depth", 16), Min = 4, Max = 60 },
                new FormField { Key = "leg", Label = "Leg width", Kind = "length", Value = ToolSettings.Number("shapes.bench-leg", 4), Min = 1, Max = 36 },
                new FormField { Key = "notes", Label = "Add dowel marks", Kind = "check", Value = NotesOn });
            if (f == null) return;
            double L = Num(f, "l"), T = Num(f, "t"), H = Num(f, "h"), D = Num(f, "depth"), lw = Num(f, "leg");
            bool notes = (bool)f["notes"];
            if (T >= H) throw new ToolStop("The seat is thicker than the bench is high.");
            if (2 * lw >= L) throw new ToolStop("The legs are wider than the seat.");
            foreach (var (k, v) in new[] { ("shapes.bench-length", L), ("shapes.bench-seat", T), ("shapes.bench-height", H), ("shapes.bench-depth", D), ("shapes.bench-leg", lw) })
                ToolSettings.RememberNumber(k, v);
            ToolSettings.RememberSwitch(NotesKey, notes);
            ToolKit.Run("Bench", d =>
            {
                var layer = ShapesDraw.Layer(d);
                var (x, y) = ShapesDraw.Spot(d, L, H);
                var all = BenchPieces(d, layer, x, y, L, T, H, D, lw, Math.Min(6, L * 0.12), "Bench seat", "Bench leg", out var legs);
                if (notes)
                {
                    var nl = ShapesDraw.NotesLayer(d.ActivePage);
                    double th = Math.Max(0.15, Math.Min(0.3, L * 0.006));
                    foreach (var lx in legs) all.AddRange(ShapesDraw.Dowel(nl, lx, y + H - T, Math.Min(0.25, lw * 0.08)));
                    all.Add(ShapesDraw.Note(nl, x, y - th * 1.6, "Seat set on 1 dowel 1/2\" x 4\" per leg and setting compound", th));
                }
                ShapesDraw.Select(d, all.Where(z => z != null));
            });
        }

        private static List<Shape> BenchPieces(Document d, Layer layer, double x, double y, double L, double T, double H, double D,
                                               double lw, double inset, string seatName, string legName, out List<double> legMiddles)
        {
            var all = new List<Shape>();
            legMiddles = new List<double>();
            foreach (var lx in new[] { x + inset, x + L - inset - lw })
            {
                var leg = ShapesSketch.At(lx, y, 1);
                leg.Use(legName, Polish, 1).Rect(0, 0, lw, H - T);
                all.Add(Piece(d, layer, leg, legName, "benchleg", D));
                legMiddles.Add(lx + lw / 2);
            }
            var seat = ShapesSketch.At(x, y, 1);
            seat.Use(seatName, Polish, 1).Rect(0, H - T, L, H);
            all.Add(Piece(d, layer, seat, seatName, "bench", D));
            return all;
        }

        /// <summary>"Cremation bench…": a bench on two pedestals that hold the urns, with lettering areas.</summary>
        internal static void CremationBench(ToolArgs a)
        {
            var f = ToolDialogs.Form("Cremation bench", "A starter cremation bench (front view): a seat on two hollow pedestals.",
                new FormField { Key = "l", Label = "Seat length", Kind = "length", Value = ToolSettings.Number("shapes.cbench-length", 48), Min = 24, Max = 240 },
                new FormField { Key = "t", Label = "Seat thickness", Kind = "length", Value = ToolSettings.Number("shapes.cbench-seat", 4), Min = 2, Max = 24 },
                new FormField { Key = "h", Label = "Height to the top of the seat", Kind = "length", Value = ToolSettings.Number("shapes.cbench-height", 20), Min = 10, Max = 60 },
                new FormField { Key = "p", Label = "Pedestal width", Kind = "length", Value = ToolSettings.Number("shapes.cbench-pedestal", 14), Min = 6, Max = 48 },
                new FormField { Key = "depth", Label = "Depth (front to back)", Kind = "length", Value = ToolSettings.Number("shapes.cbench-depth", 18), Min = 8, Max = 60 });
            if (f == null) return;
            double L = Num(f, "l"), T = Num(f, "t"), H = Num(f, "h"), P = Num(f, "p"), D = Num(f, "depth");
            if (T >= H - 6) throw new ToolStop("The seat is too thick for this height: the pedestals need room for the urns.");
            if (2 * P >= L) throw new ToolStop("The pedestals are wider than the seat.");
            foreach (var (k, v) in new[] { ("shapes.cbench-length", L), ("shapes.cbench-seat", T), ("shapes.cbench-height", H), ("shapes.cbench-pedestal", P), ("shapes.cbench-depth", D) })
                ToolSettings.RememberNumber(k, v);
            ToolKit.Run("Cremation bench", d =>
            {
                var layer = ShapesDraw.Layer(d);
                var (x, y) = ShapesDraw.Spot(d, L, H);
                double inset = Math.Min(3, L * 0.05);
                var all = BenchPieces(d, layer, x, y, L, T, H, D, P, inset, "Bench seat", "Pedestal", out var mids);
                var nl = ShapesDraw.NotesLayer(d.ActivePage);
                double th = Math.Max(0.15, Math.Min(0.3, L * 0.006));
                double ph = H - T;
                foreach (var m in mids)
                {
                    double px = m - P / 2;
                    // the urn compartment (a door on the front), lettering above it
                    double door = Math.Min(ph * 0.5, P - 3);
                    all.AddRange(ShapesDraw.LetteringArea(nl, px + 1.5, y + 1.5, P - 3, door, "Urn space (niche door)"));
                    all.AddRange(ShapesDraw.LetteringArea(nl, px + 1.5, y + 1.5 + door + 1, P - 3, ph - door - 3.5, "Lettering area"));
                }
                all.AddRange(ShapesDraw.LetteringArea(nl, x + 1, y + H - T + 0.5, L - 2, T - 1, "Lettering area (seat front)"));
                all.Add(ShapesDraw.Note(nl, x, y - th * 1.6, "Cremation bench: seat " + ShapesDraw.In(L) + " x " + ShapesDraw.In(D) + " x " + ShapesDraw.In(T)
                                                         + ", pedestals " + ShapesDraw.In(P) + " wide, hollow for urns", th));
                ShapesDraw.Select(d, all.Where(z => z != null));
            });
        }

        // ------------------------------------------------------------------ sundial

        /// <summary>"Sundial…": a base, pedestal, cap and dial with its gnomon, a lettering area, and the dial seen from above.</summary>
        internal static void Sundial(ToolArgs a)
        {
            var f = ToolDialogs.Form("Sundial", "A starter sundial (front view) with a top view of the dial.",
                new FormField { Key = "h", Label = "Overall height", Kind = "length", Value = ToolSettings.Number("shapes.sundial-height", 42), Min = 18, Max = 120 },
                new FormField { Key = "p", Label = "Pedestal width", Kind = "length", Value = ToolSettings.Number("shapes.sundial-pedestal", 12), Min = 6, Max = 48 },
                new FormField { Key = "lat", Label = "Latitude of the site", Kind = "number", Unit = "°", Value = ToolSettings.Number(LatitudeKey, 40), Min = 10, Max = 65,
                                Help = "Sets the hour lines on the top view and the gnomon's angle." });
            if (f == null) return;
            double H = Num(f, "h"), P = Num(f, "p"), lat = Num(f, "lat");
            ToolSettings.RememberNumber("shapes.sundial-height", H);
            ToolSettings.RememberNumber("shapes.sundial-pedestal", P);
            ToolSettings.RememberNumber(LatitudeKey, lat);
            double baseW = P * 1.6, baseH = Math.Max(3, H * 0.1), capW = P * 1.35, capH = Math.Max(1.5, H * 0.06), dialW = P * 1.15, plate = 0.5;
            double tan = Math.Tan(lat * Math.PI / 180);
            double gnomonL = Math.Min(dialW * 0.42, H * 0.2 / tan), gnomonH = gnomonL * tan;   // its slope is the latitude
            double pedH = H - baseH - capH - plate - gnomonH;
            if (pedH < 6) throw new ToolStop("The sundial is too short for its parts. Make it taller.");
            ToolKit.Run("Sundial", d =>
            {
                var layer = ShapesDraw.Layer(d);
                var (x, y) = ShapesDraw.Spot(d, baseW + 4 + dialW, H);
                double cx = x + baseW / 2;
                var all = new List<Shape>();
                var s1 = ShapesSketch.At(cx, y, 1); s1.Use("Base", Polish, 1).Rect(-baseW / 2, 0, baseW / 2, baseH);
                all.Add(Piece(d, layer, s1, "Sundial base", "base1", baseW));
                var s2 = ShapesSketch.At(cx, y + baseH, 1); s2.Use("Pedestal", Polish, 1).Rect(-P / 2, 0, P / 2, pedH);
                all.Add(Piece(d, layer, s2, "Sundial pedestal", "pedestal", P));
                var s3 = ShapesSketch.At(cx, y + baseH + pedH, 1); s3.Use("Cap", Polish, 1).Rect(-capW / 2, 0, capW / 2, capH);
                all.Add(Piece(d, layer, s3, "Sundial cap", "cap", capW));
                var s4 = ShapesSketch.At(cx, y + baseH + pedH + capH, 1);
                s4.Use("Dial plate", 60, 1).Rect(-dialW / 2, 0, dialW / 2, plate);
                s4.Use("Gnomon", 70, 1).Poly(-gnomonL / 2, plate, gnomonL / 2, plate, -gnomonL / 2, plate + gnomonH);
                all.Add(Piece(d, layer, s4, "Sundial dial", "dial", plate));

                var nl = ShapesDraw.NotesLayer(d.ActivePage);
                double th = Math.Max(0.15, Math.Min(0.3, P * 0.02));
                all.AddRange(ShapesDraw.LetteringArea(nl, cx - P / 2 + 1.5, y + baseH + pedH * 0.25, P - 3, pedH * 0.5, "Lettering area"));
                // the dial from above: hour lines of a horizontal dial for this latitude (noon at the top)
                double r = dialW / 2, ox = x + baseW + 4 + r, oy = y + H - r - 1;
                var ring = nl.CreateEllipse2(ox, oy, r, r);
                ring.Fill.ApplyNoFill(); ring.Outline.SetProperties(0.015, Color: ShapesDraw.Navy);
                ToolKit.SetTag(ring, ShapesDraw.PlotTag, "omit"); ToolKit.SetTag(ring, Pieces.PieceTag, "0");
                all.Add(ring);
                double sinLat = Math.Sin(lat * Math.PI / 180);
                for (int hr = -6; hr <= 6; hr++)
                {
                    double ang = Math.Atan2(sinLat * Math.Sin(hr * Math.PI / 12), Math.Cos(hr * Math.PI / 12));   // from noon
                    double ex = ox + r * 0.92 * Math.Sin(ang), ey = oy + r * 0.92 * Math.Cos(ang);
                    all.Add(ShapesDraw.Mark(nl, ox, oy, ex, ey));
                }
                all.Add(ShapesDraw.Note(nl, ox - r, oy - r - th * 1.8, "Dial from above: noon line to true north", th));
                all.Add(ShapesDraw.Note(nl, ox - r, oy - r - th * 3.4, "Gnomon angle " + ToolDialogs.Num(Math.Round(lat, 1)) + "° (the latitude)", th));
                ShapesDraw.Select(d, all.Where(z => z != null));
            });
        }
    }
}
