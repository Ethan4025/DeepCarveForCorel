using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Drawing in a coordinate system of our own (u, v) that a map turns into inches: a scaled and moved box for the
    /// columns, vases and templates, or a band bent along a line for the moldings. Each named part is one CorelDRAW
    /// curve (several sub-paths: holes show through, as CorelDRAW fills alternate sub-paths). Parts are drawn in the
    /// order they were first named.
    /// </summary>
    internal sealed class ShapesSketch
    {
        internal sealed class Part
        {
            public string Name;
            public readonly ShapesPath Path = new ShapesPath();
            /// <summary>Gray fill (K 0..100), or -1 for no fill.</summary>
            public int K = -1;
            /// <summary>Outline width (in), 0 for none.</summary>
            public double Line;
            /// <summary>Kept off plot pages and cut files (a proof-only look such as shading).</summary>
            public bool Omit;
            public int Ops;
        }

        private const double Kappa = 0.5522847498;
        private readonly Func<double, double, (double X, double Y)> _map;
        private readonly List<Part> _parts = new List<Part>();
        private Part _p;
        private double _u, _v, _u0, _v0;
        private bool _open;

        /// <summary>When the map bends (a band along a line), lines and curves are drawn as short straight steps:
        /// this many per unit of u (and of v). 0 = the map is straight (scale and move): real curves are kept.</summary>
        public double Steps;

        public ShapesSketch(Func<double, double, (double X, double Y)> map, double steps = 0) { _map = map; Steps = steps; }

        /// <summary>u, v in inches-per-unit <paramref name="scale"/> from the point (<paramref name="x"/>, <paramref name="y"/>).</summary>
        public static ShapesSketch At(double x, double y, double scale) => new ShapesSketch((u, v) => (x + u * scale, y + v * scale));

        public IReadOnlyList<Part> Parts => _parts;

        /// <summary>Draws into the part with this name from now on (made on first use: fill K, outline width).</summary>
        public ShapesSketch Use(string name, int k, double line = 0, bool omit = false)
        {
            End();
            _p = _parts.FirstOrDefault(p => p.Name == name);
            if (_p == null) { _p = new Part { Name = name, K = k, Line = line, Omit = omit }; _parts.Add(_p); }
            return this;
        }

        private (double X, double Y) Map(double u, double v) => _map(u, v);

        private void Need()
        {
            if (_p == null) Use("Shape", 30);
        }

        public ShapesSketch M(double u, double v)
        {
            Need();
            End();
            var p = Map(u, v);
            _p.Path.MoveTo(p.X, p.Y);
            _p.Ops++;
            _u = _u0 = u; _v = _v0 = v; _open = true;
            return this;
        }

        public ShapesSketch L(double u, double v)
        {
            if (!_open) return M(u, v);
            int n = Steps <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling((Math.Abs(u - _u) + Math.Abs(v - _v)) * Steps));
            for (int i = 1; i <= n; i++)
            {
                double t = (double)i / n;
                var p = Map(_u + (u - _u) * t, _v + (v - _v) * t);
                _p.Path.LineTo(p.X, p.Y);
            }
            _u = u; _v = v;
            return this;
        }

        public ShapesSketch C(double u1, double v1, double u2, double v2, double u, double v)
        {
            if (!_open) M(_u, _v);
            if (Steps <= 0)
            {
                var a = Map(u1, v1); var b = Map(u2, v2); var e = Map(u, v);
                _p.Path.CurveTo(a.X, a.Y, b.X, b.Y, e.X, e.Y);
            }
            else
            {
                double chord = Math.Abs(u1 - _u) + Math.Abs(v1 - _v) + Math.Abs(u2 - u1) + Math.Abs(v2 - v1) + Math.Abs(u - u2) + Math.Abs(v - v2);
                int n = Math.Max(4, (int)Math.Ceiling(chord * Steps));
                double u0 = _u, v0 = _v;
                for (int i = 1; i <= n; i++)
                {
                    double t = (double)i / n, s = 1 - t;
                    double pu = s * s * s * u0 + 3 * s * s * t * u1 + 3 * s * t * t * u2 + t * t * t * u;
                    double pv = s * s * s * v0 + 3 * s * s * t * v1 + 3 * s * t * t * v2 + t * t * t * v;
                    var p = Map(pu, pv);
                    _p.Path.LineTo(p.X, p.Y);
                }
            }
            _u = u; _v = v;
            return this;
        }

        /// <summary>A circular arc (in u, v) from where the pen is, through (<paramref name="um"/>, <paramref name="vm"/>),
        /// to (<paramref name="u"/>, <paramref name="v"/>).</summary>
        public ShapesSketch A(double um, double vm, double u, double v)
        {
            if (!_open) M(_u, _v);
            if (!ShapesPath.Circle(_u, _v, um, vm, u, v, out var cu, out var cv, out var r)) return L(u, v);
            double a1 = Math.Atan2(_v - cv, _u - cu), a2 = Math.Atan2(vm - cv, um - cu), a3 = Math.Atan2(v - cv, u - cu);
            double to3 = Turn(a3 - a1), to2 = Turn(a2 - a1);
            double sweep = to2 < to3 ? to3 : to3 - 2 * Math.PI;
            int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2) - 1e-9));
            double step = sweep / n, k = 4.0 / 3.0 * Math.Tan(step / 4);
            double a = a1;
            for (int i = 0; i < n; i++)
            {
                double b = a + step;
                double x0 = cu + r * Math.Cos(a), y0 = cv + r * Math.Sin(a);
                double x3 = i == n - 1 ? u : cu + r * Math.Cos(b), y3 = i == n - 1 ? v : cv + r * Math.Sin(b);
                C(x0 - k * r * Math.Sin(a), y0 + k * r * Math.Cos(a), x3 + k * r * Math.Sin(b), y3 - k * r * Math.Cos(b), x3, y3);
                a = b;
            }
            return this;
        }

        private static double Turn(double a)
        {
            while (a < 0) a += 2 * Math.PI;
            while (a >= 2 * Math.PI) a -= 2 * Math.PI;
            return a;
        }

        /// <summary>Closes the sub-path being drawn.</summary>
        public ShapesSketch Z()
        {
            if (!_open) return this;
            if (Math.Abs(_u - _u0) > 1e-9 || Math.Abs(_v - _v0) > 1e-9) L(_u0, _v0);
            _p.Path.Close();
            _open = false;
            return this;
        }

        /// <summary>Leaves the sub-path being drawn open (a line, not a shape).</summary>
        public ShapesSketch End() { _open = false; return this; }

        /// <summary>A closed outline through the points (u1, v1, u2, v2, ...).</summary>
        public ShapesSketch Poly(params double[] uv)
        {
            if (uv.Length < 4) return this;
            M(uv[0], uv[1]);
            for (int i = 2; i + 1 < uv.Length; i += 2) L(uv[i], uv[i + 1]);
            return Z();
        }

        /// <summary>An open line through the points (u1, v1, u2, v2, ...).</summary>
        public ShapesSketch Polyline(params double[] uv)
        {
            if (uv.Length < 4) return this;
            M(uv[0], uv[1]);
            for (int i = 2; i + 1 < uv.Length; i += 2) L(uv[i], uv[i + 1]);
            return End();
        }

        public ShapesSketch Rect(double u0, double v0, double u1, double v1) => Poly(u0, v0, u1, v0, u1, v1, u0, v1);

        /// <summary>A rectangle whose two short ends are half circles (a torus molding, a flute).</summary>
        public ShapesSketch Pill(double u0, double v0, double u1, double v1)
        {
            double w = u1 - u0, h = v1 - v0;
            if (w >= h)
            {
                double r = h / 2;
                M(u0 + r, v0).L(u1 - r, v0).A(u1, v0 + r, u1 - r, v1).L(u0 + r, v1).A(u0, v0 + r, u0 + r, v0);
            }
            else
            {
                double r = w / 2;
                M(u1, v0 + r).L(u1, v1 - r).A(u0 + r, v1, u0, v1 - r).L(u0, v0 + r).A(u0 + r, v0, u1, v0 + r);
            }
            return Z();
        }

        /// <summary>An ellipse around (cu, cv).</summary>
        public ShapesSketch Oval(double cu, double cv, double ru, double rv)
        {
            M(cu + ru, cv);
            C(cu + ru, cv + rv * Kappa, cu + ru * Kappa, cv + rv, cu, cv + rv);
            C(cu - ru * Kappa, cv + rv, cu - ru, cv + rv * Kappa, cu - ru, cv);
            C(cu - ru, cv - rv * Kappa, cu - ru * Kappa, cv - rv, cu, cv - rv);
            C(cu + ru * Kappa, cv - rv, cu + ru, cv - rv * Kappa, cu + ru, cv);
            return Z();
        }

        /// <summary>
        /// Draws every part that has something in it onto <paramref name="layer"/> (inches) and returns the shapes in the
        /// order drawn (the first is at the back).
        /// </summary>
        public List<Shape> Draw(Document d, Layer layer)
        {
            End();
            var made = new List<Shape>();
            try
            {
                foreach (var p in _parts)
                {
                    if (p.Ops == 0) continue;
                    var s = layer.CreateCurve(p.Path.ToCurve(d));
                    made.Add(s);
                    try { s.Name = p.Name; } catch { }
                    if (p.K >= 0) s.Fill.ApplyUniformFill(ToolKit.Shade(p.K)); else s.Fill.ApplyNoFill();
                    if (p.Line > 0) s.Outline.SetProperties(p.Line, Color: ToolKit.Gray(100));
                    else { try { s.Outline.SetNoOutline(); } catch { } }
                    if (p.Omit) ToolKit.SetTag(s, ShapesDraw.PlotTag, "omit");
                }
                // a shape made later is in front: CreateCurve puts each new shape on top, as wanted
            }
            catch
            {
                foreach (var m in made) { try { m.Delete(); } catch { } }
                throw;
            }
            return made;
        }
    }
}
