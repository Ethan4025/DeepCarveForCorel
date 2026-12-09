using System;
using System.Collections.Generic;
using System.Globalization;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Reads SVG path data (the Shape Builder's outlines, in inches) into a <see cref="ShapesPath"/> that CorelDRAW can
    /// draw. Every SVG command is taken: M L H V C S Q T A Z, absolute and relative. Lines and cubic curves are copied
    /// exactly; a quadratic curve becomes the cubic curve that is the same curve; an arc becomes cubic curves of at most a
    /// quarter turn each (the usual way, off by less than 0.03% of the radius). The builder's own geometry is never
    /// re-worked here: what it sends is what gets drawn.
    /// </summary>
    internal sealed class SbPath
    {
        /// <summary>The outline, y up (CorelDRAW's way), not yet moved into place.</summary>
        public ShapesPath Path = new ShapesPath();
        public double Left = double.MaxValue, Right = double.MinValue, Bottom = double.MaxValue, Top = double.MinValue;
        public int SubPaths;

        public bool Empty => SubPaths == 0 || Left > Right;
        public double Width => Empty ? 0 : Right - Left;
        public double Height => Empty ? 0 : Top - Bottom;

        private readonly bool _flip;           // y down in the data (SVG's own way): turned over here

        private SbPath(bool yDown) { _flip = yDown; }

        /// <summary>
        /// Reads one or more pieces of path data into one outline (each later piece adds its own sub-paths: holes cut
        /// through the part). <paramref name="yDown"/>: the data measures y downwards (as an SVG file does); by default it
        /// measures y upwards, as the bridge contract says. Throws <see cref="FormatException"/> with plain words.
        /// </summary>
        public static SbPath Parse(IEnumerable<string> data, bool yDown = false)
        {
            var p = new SbPath(yDown);
            foreach (var d in data) if (!string.IsNullOrWhiteSpace(d)) p.Read(d);
            return p;
        }

        // ------------------------------------------------------------------ reading

        private double _cx, _cy, _sx, _sy;          // current point, start of the sub-path (data's own coordinates)
        private double _lcx, _lcy;                  // last control point (for S / T)
        private char _last;
        private bool _open;                         // a sub-path has started (M seen)

        private void Read(string d)
        {
            int i = 0;
            char cmd = '\0';
            _last = '\0';
            _open = false;
            _cx = _cy = _sx = _sy = 0;
            int lastPass = -1;
            while (true)
            {
                SkipSpace(d, ref i);
                if (i >= d.Length) break;
                // progress guard: a pass that read nothing would loop forever and freeze CorelDRAW
                if (i == lastPass) throw new FormatException("the outline has something it cannot read at character " + i);
                lastPass = i;
                char c = d[i];
                if (char.IsLetter(c)) { cmd = c; i++; }
                else if (cmd == 'Z' || cmd == 'z') throw new FormatException("a number follows a close (Z)");
                else if (cmd == '\0') throw new FormatException("the outline does not start with a move (M)");
                // an M followed by more pairs goes on as L (m as l)
                switch (cmd)
                {
                    case 'M': case 'm':
                        {
                            double x = Num(d, ref i), y = Num(d, ref i);
                            if (cmd == 'm') { x += _cx; y += _cy; }   // the first m of the data is from 0,0: absolute
                            Move(x, y);
                            cmd = cmd == 'm' ? 'l' : 'L';
                            _last = 'M';
                            continue;
                        }
                    case 'Z': case 'z':
                        Close();
                        _last = 'Z';
                        continue;   // the Z letter itself was consumed above; a number after it throws on the next pass
                }
                if (!_open) throw new FormatException("a line or curve comes before the first move (M)");
                bool rel = char.IsLower(cmd);
                double ox = rel ? _cx : 0, oy = rel ? _cy : 0;
                switch (char.ToUpperInvariant(cmd))
                {
                    case 'L': Line(ox + Num(d, ref i), oy + Num(d, ref i)); break;
                    case 'H': Line(ox + Num(d, ref i), _cy); break;
                    case 'V': Line(_cx, oy + Num(d, ref i)); break;
                    case 'C':
                        {
                            double x1 = ox + Num(d, ref i), y1 = oy + Num(d, ref i), x2 = ox + Num(d, ref i), y2 = oy + Num(d, ref i), x = ox + Num(d, ref i), y = oy + Num(d, ref i);
                            Cubic(x1, y1, x2, y2, x, y);
                            break;
                        }
                    case 'S':
                        {
                            double x1 = _cx, y1 = _cy;
                            if (_last == 'C' || _last == 'S') { x1 = 2 * _cx - _lcx; y1 = 2 * _cy - _lcy; }
                            double x2 = ox + Num(d, ref i), y2 = oy + Num(d, ref i), x = ox + Num(d, ref i), y = oy + Num(d, ref i);
                            Cubic(x1, y1, x2, y2, x, y);
                            break;
                        }
                    case 'Q':
                        {
                            double qx = ox + Num(d, ref i), qy = oy + Num(d, ref i), x = ox + Num(d, ref i), y = oy + Num(d, ref i);
                            Quad(qx, qy, x, y);
                            break;
                        }
                    case 'T':
                        {
                            double qx = _cx, qy = _cy;
                            if (_last == 'Q' || _last == 'T') { qx = 2 * _cx - _lcx; qy = 2 * _cy - _lcy; }
                            double x = ox + Num(d, ref i), y = oy + Num(d, ref i);
                            Quad(qx, qy, x, y);
                            break;
                        }
                    case 'A':
                        {
                            double rx = Num(d, ref i), ry = Num(d, ref i), rot = Num(d, ref i);
                            bool large = Flag(d, ref i), sweep = Flag(d, ref i);
                            double x = ox + Num(d, ref i), y = oy + Num(d, ref i);
                            Arc(rx, ry, rot, large, sweep, x, y);
                            break;
                        }
                    default:
                        throw new FormatException("the outline has a step it cannot read (" + cmd + ")");
                }
                _last = char.ToUpperInvariant(cmd);
            }
        }

        private void Move(double x, double y)
        {
            _cx = _sx = x; _cy = _sy = y;
            _open = true;
            SubPaths++;
            var (X, Y) = Out(x, y);
            Path.MoveTo(X, Y);
            Grow(X, Y);
        }

        private void Line(double x, double y)
        {
            _cx = x; _cy = y;
            var (X, Y) = Out(x, y);
            Path.LineTo(X, Y);
            Grow(X, Y);
        }

        private void Cubic(double x1, double y1, double x2, double y2, double x, double y)
        {
            _lcx = x2; _lcy = y2;
            _cx = x; _cy = y;
            var a = Out(x1, y1); var b = Out(x2, y2); var e = Out(x, y);
            Path.CurveTo(a.X, a.Y, b.X, b.Y, e.X, e.Y);
            Grow(a.X, a.Y); Grow(b.X, b.Y); Grow(e.X, e.Y);
        }

        // a quadratic curve is exactly the cubic curve with its handles 2/3 of the way to the quadratic's control point
        private void Quad(double qx, double qy, double x, double y)
        {
            double x0 = _cx, y0 = _cy;
            Cubic(x0 + 2.0 / 3 * (qx - x0), y0 + 2.0 / 3 * (qy - y0), x + 2.0 / 3 * (qx - x), y + 2.0 / 3 * (qy - y), x, y);
            _lcx = qx; _lcy = qy;        // T reflects the quadratic's own control point
        }

        private void Close()
        {
            if (!_open) return;
            Path.Close();
            _cx = _sx; _cy = _sy;
            _open = false;
        }

        // SVG 1.1 implementation notes F.6.5 / F.6.6: endpoint arc -> centre arc -> cubic pieces of at most 90 degrees
        private void Arc(double rx, double ry, double rotDeg, bool large, bool sweep, double x, double y)
        {
            double x1 = _cx, y1 = _cy;
            if (Math.Abs(x - x1) < 1e-12 && Math.Abs(y - y1) < 1e-12) return;          // no arc at all
            rx = Math.Abs(rx); ry = Math.Abs(ry);
            if (rx < 1e-12 || ry < 1e-12) { Line(x, y); return; }
            double phi = rotDeg * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
            double dx = (x1 - x) / 2, dy = (y1 - y) / 2;
            double x1p = cos * dx + sin * dy, y1p = -sin * dx + cos * dy;
            double lambda = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
            if (lambda > 1) { var s = Math.Sqrt(lambda); rx *= s; ry *= s; }
            double num = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p;
            double den = rx * rx * y1p * y1p + ry * ry * x1p * x1p;
            double k = den < 1e-24 ? 0 : Math.Sqrt(Math.Max(0, num / den));
            if (large == sweep) k = -k;
            double cxp = k * rx * y1p / ry, cyp = -k * ry * x1p / rx;
            double cx = cos * cxp - sin * cyp + (x1 + x) / 2, cy = sin * cxp + cos * cyp + (y1 + y) / 2;
            double t1 = Angle(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry);
            double dt = Angle((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry);
            if (!sweep && dt > 0) dt -= 2 * Math.PI;
            else if (sweep && dt < 0) dt += 2 * Math.PI;
            int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(dt) / (Math.PI / 2) - 1e-9));
            double step = dt / n, h = 4.0 / 3.0 * Math.Tan(step / 4);
            double a = t1;
            for (int j = 0; j < n; j++)
            {
                double b = a + step;
                double ca = Math.Cos(a), sa = Math.Sin(a), cb = Math.Cos(b), sb = Math.Sin(b);
                // on the unit circle, then scaled, turned and moved
                double p1x = ca - h * sa, p1y = sa + h * ca;
                double p2x = cb + h * sb, p2y = sb - h * cb;
                double ex = cb, ey = sb;
                (double X, double Y) T(double ux, double uy) => (cos * rx * ux - sin * ry * uy + cx, sin * rx * ux + cos * ry * uy + cy);
                var c1 = T(p1x, p1y); var c2 = T(p2x, p2y);
                var e = j == n - 1 ? (x, y) : T(ex, ey);
                Cubic(c1.Item1, c1.Item2, c2.Item1, c2.Item2, e.Item1, e.Item2);
                a = b;
            }
            _cx = x; _cy = y;
        }

        private static double Angle(double ux, double uy, double vx, double vy)
        {
            double dot = ux * vx + uy * vy, len = Math.Sqrt((ux * ux + uy * uy) * (vx * vx + vy * vy));
            double ang = Math.Acos(Math.Max(-1, Math.Min(1, len < 1e-24 ? 1 : dot / len)));
            return ux * vy - uy * vx < 0 ? -ang : ang;
        }

        private (double X, double Y) Out(double x, double y) => (x, _flip ? -y : y);

        private void Grow(double x, double y)
        {
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y))
                throw new FormatException("the outline has a point that is not a number");
            if (Math.Abs(x) > 100000 || Math.Abs(y) > 100000) throw new FormatException("the outline is far too big");
            if (x < Left) Left = x; if (x > Right) Right = x;
            if (y < Bottom) Bottom = y; if (y > Top) Top = y;
        }

        // ------------------------------------------------------------------ numbers

        private static void SkipSpace(string d, ref int i)
        {
            while (i < d.Length && (char.IsWhiteSpace(d[i]) || d[i] == ',')) i++;
        }

        private static double Num(string d, ref int i)
        {
            SkipSpace(d, ref i);
            int start = i;
            if (i < d.Length && (d[i] == '+' || d[i] == '-')) i++;
            bool dot = false, digits = false;
            while (i < d.Length)
            {
                char c = d[i];
                if (char.IsDigit(c)) { digits = true; i++; }
                else if (c == '.' && !dot) { dot = true; i++; }
                else break;
            }
            if (digits && i < d.Length && (d[i] == 'e' || d[i] == 'E'))
            {
                int save = i;
                i++;
                if (i < d.Length && (d[i] == '+' || d[i] == '-')) i++;
                if (i < d.Length && char.IsDigit(d[i])) { while (i < d.Length && char.IsDigit(d[i])) i++; }
                else i = save;
            }
            if (!digits) throw new FormatException("a number is missing in the outline");
            return double.Parse(d.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        // arc flags may be written without separators ("a5 5 0 105 5")
        private static bool Flag(string d, ref int i)
        {
            SkipSpace(d, ref i);
            if (i < d.Length && (d[i] == '0' || d[i] == '1')) { var on = d[i] == '1'; i++; return on; }
            throw new FormatException("an arc in the outline is missing its flags");
        }
    }
}
