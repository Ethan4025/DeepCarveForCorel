// Ported from the owner's sign-file converter (hpgl.js), 2026-12-12: HPGL / HP-GL/2 plot files (.plt) as FlexiSIGN,
// Gerber OMEGA and most sign software write them for cutters. 1016 plotter units per inch unless IP/SC scaling is used.
// Reads IN, PU, PD, PA, PR, SP, AA, AR, CI, EA/ER/RA/RR (as outlines), IP, SC; other commands are ignored.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SignFiles
{
    internal static class HpglFile
    {
        const double Unit = 1.0 / 1016;

        internal static List<SignShape> Read(byte[] file, ICollection<string> notes)
        {
            var txt = Encoding.GetEncoding(28591).GetString(file);
            var shapes = new List<SignShape>();
            double x = 0, y = 0;
            bool down = false, rel = false;
            int pen = 1;
            double[] Pp = null, Sc = null;     // IP (P1, P2 in plotter units) + SC (user xmin, xmax, ymin, ymax)
            P T(double u, double v) => Sc != null && Pp != null
                ? new P((Pp[0] + (u - Sc[0]) * (Pp[2] - Pp[0]) / (Sc[1] - Sc[0])) * Unit, (Pp[1] + (v - Sc[2]) * (Pp[3] - Pp[1]) / (Sc[3] - Sc[2])) * Unit)
                : new P(u * Unit, v * Unit);
            Sub cur = null;
            void Flush() { if (cur != null && cur.Segs.Count > 0) shapes.Add(new SignShape("Pen " + pen, cur)); cur = null; }
            void LineTo(double nx, double ny)
            {
                if (down)
                {
                    if (cur == null) cur = new Sub { Start = T(x, y) };
                    cur.Segs.Add(Seg.Line(T(nx, ny)));
                }
                x = nx; y = ny;
            }
            void ArcTo(double cx, double cy, double sweepDeg)
            {
                double r = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)), a0 = Math.Atan2(y - cy, x - cx), sw = sweepDeg * Math.PI / 180;
                int k = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweepDeg) / 5));
                for (int i = 1; i <= k; i++) { double a = a0 + sw * i / k; LineTo(cx + r * Math.Cos(a), cy + r * Math.Sin(a)); }
            }

            // commands: two letters + parameters, ended by ';' or by the next command letter pair
            foreach (Match m in Regex.Matches(txt, @"([A-Z]{2})([^A-Z;]*);?"))
            {
                var c = m.Groups[1].Value;
                var args = m.Groups[2].Value.Split(new[] { ' ', '\t', '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(a => double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN).ToArray();
                switch (c)
                {
                    case "IN": Flush(); x = y = 0; down = false; rel = false; Pp = Sc = null; break;
                    case "SP": Flush(); pen = args.Length > 0 && !double.IsNaN(args[0]) ? (int)args[0] : 0; break;
                    case "PU": case "PD": case "PA": case "PR":
                        if (c == "PU") { Flush(); down = false; }
                        if (c == "PD") down = true;
                        if (c == "PA") rel = false;
                        if (c == "PR") rel = true;
                        for (int i = 0; i + 1 < args.Length; i += 2)
                        {
                            double nx = rel ? x + args[i] : args[i], ny = rel ? y + args[i + 1] : args[i + 1];
                            if (double.IsNaN(nx) || double.IsNaN(ny)) continue;
                            if (!down) { Flush(); x = nx; y = ny; } else LineTo(nx, ny);
                        }
                        break;
                    case "AA": if (args.Length >= 3) ArcTo(args[0], args[1], args[2]); break;
                    case "AR": if (args.Length >= 3) ArcTo(x + args[0], y + args[1], args[2]); break;
                    case "CI":
                        if (args.Length >= 1)
                        {
                            double r = args[0];
                            var s = new Sub { Start = T(x + r, y), Closed = true };
                            for (int i = 1; i <= 72; i++) { double a = 2 * Math.PI * i / 72; s.Segs.Add(Seg.Line(T(x + r * Math.Cos(a), y + r * Math.Sin(a)))); }
                            shapes.Add(new SignShape("Pen " + pen, s));
                        }
                        break;
                    case "EA": case "ER": case "RA": case "RR":
                        if (args.Length >= 2)
                        {
                            bool abs = c == "EA" || c == "RA";
                            double ax = abs ? args[0] : x + args[0], ay = abs ? args[1] : y + args[1];
                            var s = new Sub { Start = T(x, y), Closed = true };
                            s.Segs.Add(Seg.Line(T(ax, y)));
                            s.Segs.Add(Seg.Line(T(ax, ay)));
                            s.Segs.Add(Seg.Line(T(x, ay)));
                            s.Segs.Add(Seg.Line(T(x, y)));
                            shapes.Add(new SignShape("Pen " + pen, s));
                        }
                        break;
                    case "IP":
                        Pp = args.Length >= 4 ? args.Take(4).ToArray() : null;
                        if (args.Length > 0 && args.Length < 4) notes.Add("plot file uses a short IP command, sizes may be off");
                        break;
                    case "SC":
                        bool typed = args.Length > 4 && args[4] != 0;
                        Sc = args.Length >= 4 && args[1] != args[0] && args[3] != args[2] && !typed ? args.Take(4).ToArray() : null;
                        if (typed) notes.Add("plot file uses SC type " + args[4] + " scaling, sizes may be off");
                        break;
                }
            }
            Flush();
            return shapes;
        }
    }
}
