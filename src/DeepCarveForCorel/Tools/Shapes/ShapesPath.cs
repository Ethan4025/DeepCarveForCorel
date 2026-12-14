using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// An outline drawn with lines and bezier curves, in inches (y up, as CorelDRAW measures).
    /// The stone shape builder and the arc tools build their shapes with it, so the same outline can be
    /// drawn into CorelDRAW (<see cref="ToCurve"/>) and shown as a picture in the docker (<see cref="ToSvg"/>).
    /// </summary>
    internal sealed class ShapesPath
    {
        // one step: 'M' x y, 'L' x y, 'C' c1x c1y c2x c2y x y, 'Z'
        private readonly List<(char Op, double[] P)> _ops = new List<(char, double[])>();
        private double _x, _y;

        /// <summary>The quarter-circle bezier handle length, as a share of the radius.</summary>
        private const double Kappa = 0.5522847498;

        /// <summary>The steps as drawn, read only ('M' x y, 'L' x y, 'C' c1x c1y c2x c2y x y, 'Z'): the band builder reads a
        /// built-in pattern's repeat through it (BandModel.BuiltinArt, 2026-12-14).</summary>
        internal IEnumerable<(char Op, double[] P)> Ops => _ops;

        public ShapesPath MoveTo(double x, double y) { _ops.Add(('M', new[] { x, y })); _x = x; _y = y; return this; }
        public ShapesPath LineTo(double x, double y) { _ops.Add(('L', new[] { x, y })); _x = x; _y = y; return this; }

        public ShapesPath CurveTo(double c1x, double c1y, double c2x, double c2y, double x, double y)
        {
            _ops.Add(('C', new[] { c1x, c1y, c2x, c2y, x, y }));
            _x = x; _y = y;
            return this;
        }

        public ShapesPath Close() { _ops.Add(('Z', new double[0])); return this; }

        /// <summary>A rounded corner from where the path is now to (<paramref name="toX"/>, <paramref name="toY"/>),
        /// bending towards the sharp corner at (<paramref name="cornerX"/>, <paramref name="cornerY"/>).</summary>
        public ShapesPath Corner(double cornerX, double cornerY, double toX, double toY)
        {
            if (Near(_x, toX) && Near(_y, toY)) return this;
            return CurveTo(_x + Kappa * (cornerX - _x), _y + Kappa * (cornerY - _y),
                           toX + Kappa * (cornerX - toX), toY + Kappa * (cornerY - toY), toX, toY);
        }

        /// <summary>
        /// A circular arc from where the path is now, through (<paramref name="midX"/>, <paramref name="midY"/>),
        /// to (<paramref name="endX"/>, <paramref name="endY"/>). A straight line when the three points are in a line.
        /// </summary>
        public ShapesPath ArcThrough(double midX, double midY, double endX, double endY)
        {
            if (!Circle(_x, _y, midX, midY, endX, endY, out var cx, out var cy, out var r)) return LineTo(endX, endY);
            double a1 = Math.Atan2(_y - cy, _x - cx), a2 = Math.Atan2(midY - cy, midX - cx), a3 = Math.Atan2(endY - cy, endX - cx);
            double to3 = Turn(a3 - a1), to2 = Turn(a2 - a1);
            double sweep = to2 < to3 ? to3 : to3 - 2 * Math.PI;     // the way round that passes the middle point
            int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2) - 1e-9));
            double step = sweep / n, k = 4.0 / 3.0 * Math.Tan(step / 4);
            double a = a1;
            for (int i = 0; i < n; i++)
            {
                double b = a + step;
                double x0 = cx + r * Math.Cos(a), y0 = cy + r * Math.Sin(a);
                double x3 = i == n - 1 ? endX : cx + r * Math.Cos(b), y3 = i == n - 1 ? endY : cy + r * Math.Sin(b);
                CurveTo(x0 - k * r * Math.Sin(a), y0 + k * r * Math.Cos(a),
                        x3 + k * r * Math.Sin(b), y3 - k * r * Math.Cos(b), x3, y3);
                a = b;
            }
            return this;
        }

        /// <summary>The circle through three points; false when they are (nearly) in a straight line.</summary>
        public static bool Circle(double x1, double y1, double x2, double y2, double x3, double y3, out double cx, out double cy, out double r)
        {
            double d = 2 * (x1 * (y2 - y3) + x2 * (y3 - y1) + x3 * (y1 - y2));
            double span = Math.Max(Math.Max(Dist(x1, y1, x2, y2), Dist(x2, y2, x3, y3)), Dist(x1, y1, x3, y3));
            cx = cy = r = 0;
            if (span < 1e-9 || Math.Abs(d) < 1e-9 * span * span) return false;
            double s1 = x1 * x1 + y1 * y1, s2 = x2 * x2 + y2 * y2, s3 = x3 * x3 + y3 * y3;
            cx = (s1 * (y2 - y3) + s2 * (y3 - y1) + s3 * (y1 - y2)) / d;
            cy = (s1 * (x3 - x2) + s2 * (x1 - x3) + s3 * (x2 - x1)) / d;
            r = Dist(cx, cy, x1, y1);
            return r < 1e5;                                          // nearly straight: draw a line instead
        }

        public static double Dist(double x1, double y1, double x2, double y2) => Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));

        /// <summary>The middle of the box around the outline's points (bezier handles included: close enough
        /// to tell which of two copies of a part is which).</summary>
        public (double X, double Y) Middle()
        {
            double l = double.MaxValue, r = double.MinValue, b = double.MaxValue, t = double.MinValue;
            foreach (var (_, p) in _ops)
                for (int i = 0; i + 1 < p.Length; i += 2)
                {
                    l = Math.Min(l, p[i]); r = Math.Max(r, p[i]);
                    b = Math.Min(b, p[i + 1]); t = Math.Max(t, p[i + 1]);
                }
            return l > r ? (0, 0) : ((l + r) / 2, (b + t) / 2);
        }

        /// <summary>The same outline moved by (dx, dy).</summary>
        public ShapesPath Moved(double dx, double dy)
        {
            var p = new ShapesPath();
            foreach (var (op, pts) in _ops)
            {
                var q = (double[])pts.Clone();
                for (int i = 0; i + 1 < q.Length; i += 2) { q[i] += dx; q[i + 1] += dy; }
                p._ops.Add((op, q));
            }
            p._x = _x + dx; p._y = _y + dy;
            return p;
        }

        /// <summary>The outline as a CorelDRAW curve (document units must be inches).</summary>
        public Curve ToCurve(Document doc)
        {
            var curve = doc.CreateCurve();
            SubPath sub = null;
            foreach (var (op, p) in _ops)
            {
                switch (op)
                {
                    case 'M': sub = curve.CreateSubPath(p[0], p[1]); break;
                    case 'L': sub.AppendLineSegment(p[0], p[1]); break;
                    case 'C': sub.AppendCurveSegment2(p[4], p[5], p[0], p[1], p[2], p[3]); break;
                    case 'Z': sub.Closed = true; break;
                }
            }
            return curve;
        }

        /// <summary>The outline as SVG path data, y flipped (SVG measures downwards).</summary>
        public string ToSvg()
        {
            var sb = new StringBuilder();
            foreach (var (op, p) in _ops)
            {
                sb.Append(op);
                for (int i = 0; i + 1 < p.Length; i += 2) sb.Append(' ').Append(N(p[i])).Append(' ').Append(N(-p[i + 1]));
                sb.Append(' ');
            }
            return sb.ToString().TrimEnd();
        }

        private static string N(double v) => Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);
        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;
        private static double Turn(double a) { a %= 2 * Math.PI; return a < 0 ? a + 2 * Math.PI : a; }
    }
}
