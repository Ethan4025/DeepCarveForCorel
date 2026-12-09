using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Border and molding patterns run along a line, a panel edge or the top of a cap: egg-and-dart, dentil, Greek key
    /// (fret), scroll, ogee, scotia, fluting and serpentine. Each pattern is one repeat (a "unit") drawn here in a box
    /// u 0..1 along the line by v 0..1 across it (v = 1 towards the edge); the units are bent along the line, stretched a
    /// little so a whole number fits. Ogee and scotia are shaded strips along the whole line (a proof look, never plotted).
    /// Carved parts are K100 (cut), raised parts K30 (polish). The result is one group tagged "DeepCarveMolding".
    /// </summary>
    internal static class ShapesMoldings
    {
        public const string Tag = "DeepCarveMolding";
        internal const string HeightKey = "shapes.molding-height";
        internal const string InsetKey = "shapes.molding-inset";

        internal sealed class Pattern
        {
            public string Key, Name;
            /// <summary>One repeat's length as a share of the band height.</summary>
            public double Aspect;
            /// <summary>Drawn once along the whole line (shaded strips) instead of repeated.</summary>
            public bool Continuous;
            public Action<ShapesSketch> Unit;
        }

        internal static readonly Pattern[] Patterns =
        {
            new Pattern { Key = "egg-dart", Name = "Egg-and-dart", Aspect = 0.8, Unit = EggAndDart },
            new Pattern { Key = "dentil", Name = "Dentil", Aspect = 0.6, Unit = Dentil },
            new Pattern { Key = "greek-key", Name = "Greek key (fret)", Aspect = 1.0, Unit = GreekKey },
            new Pattern { Key = "scroll", Name = "Scroll", Aspect = 1.6, Unit = Scroll },
            new Pattern { Key = "ogee", Name = "Ogee", Aspect = 1, Continuous = true, Unit = Ogee },
            new Pattern { Key = "scotia", Name = "Scotia", Aspect = 1, Continuous = true, Unit = Scotia },
            new Pattern { Key = "fluting", Name = "Fluting", Aspect = 0.45, Unit = Fluting },
            new Pattern { Key = "serpentine", Name = "Serpentine", Aspect = 2.0, Unit = Serpentine },
        };

        private const int Cut = 100, Polish = 30;
        private const double Hair = 0.005;

        // ------------------------------------------------------------------ the units (original drawings)

        private static void EggAndDart(ShapesSketch s)
        {
            // the carved channel round the egg (a U open at the top), the egg, and the dart between eggs
            s.Use("Channel", Cut);
            s.M(0.08, 0.95).C(0.08, 0.45, 0.2, 0.06, 0.5, 0.06).C(0.8, 0.06, 0.92, 0.45, 0.92, 0.95).L(0.84, 0.95)
             .C(0.84, 0.5, 0.74, 0.16, 0.5, 0.16).C(0.26, 0.16, 0.16, 0.5, 0.16, 0.95).Z();
            s.Use("Egg", Polish, Hair);
            s.M(0.5, 0.88).C(0.7, 0.88, 0.77, 0.6, 0.72, 0.45).C(0.66, 0.27, 0.58, 0.2, 0.5, 0.2)
             .C(0.42, 0.2, 0.34, 0.27, 0.28, 0.45).C(0.23, 0.6, 0.3, 0.88, 0.5, 0.88).Z();
            s.Use("Dart", Cut);
            s.Poly(-0.035, 0.95, 0.035, 0.95, 0.02, 0.35, 0.07, 0.3, 0.0, 0.08, -0.07, 0.3, -0.02, 0.35);
            s.Use("Fillet", Cut);
            s.Rect(0, 0.97, 1, 1.0);
        }

        private static void Dentil(ShapesSketch s)
        {
            // raised blocks with carved gaps, a carved fillet line under them
            s.Use("Block", Polish, Hair);
            s.Rect(0.12, 0.2, 0.88, 1.0);
            s.Use("Gap", Cut);
            s.Rect(0.88, 0.2, 1.12, 1.0);
            s.Use("Fillet", Cut);
            s.Rect(0, 0.0, 1, 0.1);
        }

        private static void GreekKey(ShapesSketch s)
        {
            // one turn of the running key on a 5 x 5 grid; its bottom bar runs into the next turn
            double g = 0.2;
            s.Use("Key", Cut);
            s.Poly(0, 0, 5 * g, 0, 5 * g, 1 * g, 1 * g, 1 * g, 1 * g, 4 * g, 3 * g, 4 * g, 3 * g, 3 * g, 2 * g, 3 * g,
                   2 * g, 2 * g, 4 * g, 2 * g, 4 * g, 5 * g, 0, 5 * g);
        }

        private static void Scroll(ShapesSketch s)
        {
            // a running wave with a curled crest (the eye of the curl shows through)
            s.Use("Wave", Cut);
            s.M(0, 0).L(1, 0).L(1, 0.22)
             .C(0.9, 0.22, 0.86, 0.4, 0.84, 0.55).C(0.8, 0.85, 0.62, 0.97, 0.45, 0.95)
             .C(0.22, 0.92, 0.12, 0.62, 0.2, 0.42).C(0.1, 0.3, 0.05, 0.22, 0, 0.22).Z();
            s.Oval(0.47, 0.6, 0.17, 0.2);         // the eye: a hole
            s.Oval(0.5, 0.58, 0.07, 0.08);        // its core
        }

        private static void Ogee(ShapesSketch s)
        {
            // an S-shaped profile seen from the front: shaded strips, light where it faces up, dark in the hollow. The strip
            // grays stay off the finish keys (10..50 by tens, and 15 Dusted since 2026-12-06), so they draw as plain grays and
            // never read as a finish: the lightest strip was K15 until then and is K16 now.
            Strips(s, new[] { (0.0, 0.18, 65), (0.18, 0.36, 45), (0.36, 0.52, 25), (0.52, 0.66, 16), (0.66, 0.82, 35), (0.82, 1.0, 55) });
        }

        private static void Scotia(ShapesSketch s)
        {
            // a hollow (cove): dark under the top lip, lighter towards the bottom
            Strips(s, new[] { (0.0, 0.25, 25), (0.25, 0.5, 45), (0.5, 0.75, 65), (0.75, 1.0, 75) });
        }

        private static void Strips(ShapesSketch s, (double V0, double V1, int K)[] strips)
        {
            int i = 0;
            foreach (var (v0, v1, k) in strips)
            {
                s.Use("Shade " + (++i), k, 0, omit: true);
                s.Rect(0, v0, 1, v1);
            }
            s.Use("Edges", -1, Hair, omit: true);
            s.Polyline(0, 1, 1, 1);
            s.Polyline(0, 0, 1, 0);
        }

        private static void Fluting(ShapesSketch s)
        {
            // one flute: a groove with round ends
            s.Use("Flute", Cut);
            s.Pill(0.22, 0.06, 0.78, 0.94);
        }

        private static void Serpentine(ShapesSketch s)
        {
            // a wavy ribbon: one full wave per repeat
            const int n = 24;
            double Top(double u) => 0.68 + 0.26 * Math.Sin(2 * Math.PI * u);
            s.Use("Ribbon", Cut);
            s.M(0, Top(0));
            for (int i = 1; i <= n; i++) { double u = (double)i / n; s.L(u, Top(u)); }
            for (int i = n; i >= 0; i--) { double u = (double)i / n; s.L(u, Top(u) - 0.36); }
            s.Z();
        }

        // ------------------------------------------------------------------ running a pattern along a line

        /// <summary>
        /// Draws the pattern along <paramref name="line"/> (its middle; v = 1 on the left). Returns the shapes made.
        /// </summary>
        internal static List<Shape> Run(Document d, Layer layer, Pattern pat, ShapesLine line, double height)
        {
            double len = line.Length;
            if (len < height * 0.5) throw new ToolStop("The line is too short for this pattern at " + ShapesDraw.In(height) + " high. Make the pattern smaller or pick a longer line.");
            if (pat.Continuous)
            {
                var sk = new ShapesSketch(line.Band(0, len, height), Math.Max(4, len / 0.1));
                pat.Unit(sk);
                return sk.Draw(d, layer);
            }
            double want = Math.Max(0.05, height * pat.Aspect);
            int n = Math.Max(1, (int)Math.Round(len / want));
            if (n > 1500) throw new ToolStop("That would be " + n + " repeats. Make the pattern taller (Height) or pick a shorter line.");
            double period = len / n;
            // one sketch whose map moves to the unit being drawn: each part becomes one shape for the whole run
            int unit = 0;
            var band = line.Band(0, len, height);
            var sketch = new ShapesSketch((u, v) => band((unit + u) * period / len, v), steps: Math.Max(8, 40 * Math.Min(1, height / Math.Max(0.1, period))));
            for (unit = 0; unit < n; unit++) pat.Unit(sketch);
            return sketch.Draw(d, layer);
        }

        /// <summary>
        /// The line a pattern runs along inside a closed outline, <paramref name="offset"/> in from the edge. Along the top
        /// it runs left to right; all the way around it runs clockwise. Either way the left of travel (v = 1) faces the
        /// edge, so the pattern is the same way up in both modes.
        /// </summary>
        internal static ShapesLine InsidePath(ShapesLine outline, double offset, bool around)
        {
            var inside = outline.Ccw().Offset(offset);
            return around ? inside.Reversed() : inside.TopRun();
        }

        /// <summary>"Border or molding…": runs a pattern along the selected line, or round / along the top of the selected shape.</summary>
        internal static void Tool(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select a line, or the panel or cap the pattern goes on.");
            if (sel.Count > 1) throw new ToolStop("Select just one line or shape.");
            var target = sel[1];
            var line0 = ToolKit.Look(d => ShapesLine.FromShape(target));
            if (line0 == null) throw new ToolStop("This works on a line, a curve or a shape such as a panel or cap, not on text, a group or a picture. Ungroup it, or draw a line where the pattern goes.");

            var names = Patterns.Select(p => p.Name).ToArray();
            int last = (int)Math.Max(0, Math.Min(names.Length - 1, ToolSettings.Number("shapes.molding-pattern", 0)));
            var fields = new List<FormField>
            {
                new FormField { Key = "pattern", Label = "Pattern", Kind = "choice", Options = names, Value = last },
                new FormField { Key = "height", Label = "Height", Kind = "length", Value = ToolSettings.Number(HeightKey, 1.0), Min = 0.1, Max = 24,
                                Help = "How wide the band of pattern is across the line." },
            };
            if (line0.Closed)
            {
                fields.Add(new FormField { Key = "where", Label = "Where", Kind = "choice", Options = new[] { "Along the top edge", "All the way around" }, Value = 0 });
                fields.Add(new FormField { Key = "inset", Label = "Inset from the edge", Kind = "length", Value = ToolSettings.Number(InsetKey, 0.5), Min = 0, Max = 24 });
            }
            var f = ToolDialogs.Form("Border or molding", line0.Closed ? "Runs the pattern inside the edge of the selected shape." : "Runs the pattern along the selected line.", fields.ToArray());
            if (f == null) return;
            var pat = Patterns[Math.Max(0, Math.Min(Patterns.Length - 1, Convert.ToInt32(f["pattern"])))];
            double height = Convert.ToDouble(f["height"], CultureInfo.InvariantCulture);
            ToolSettings.RememberNumber("shapes.molding-pattern", Array.IndexOf(Patterns, pat));
            ToolSettings.RememberNumber(HeightKey, height);
            bool around = false; double inset = 0;
            if (line0.Closed)
            {
                around = Convert.ToInt32(f["where"]) == 1;
                inset = Convert.ToDouble(f["inset"], CultureInfo.InvariantCulture);
                ToolSettings.RememberNumber(InsetKey, inset);
            }

            ShapesLine path;
            if (!line0.Closed) path = line0.LeftToRight();
            else
            {
                path = InsidePath(line0, inset + height / 2, around);
                if (path == null || path.Length < height) throw new ToolStop("The shape has no top edge long enough for the pattern. Try All the way around, or a smaller Inset or Height.");
                var b = line0.Box();
                if (b.R - b.L < 2 * inset + height || b.T - b.B < 2 * inset + height) throw new ToolStop("The shape is too small for this Inset and Height.");
            }

            ToolKit.Run(pat.Name + " molding", d =>
            {
                var layer = ShapesDraw.Editable(target) ? target.Layer : ShapesDraw.Layer(d);
                if (layer == null || !layer.Editable) layer = ShapesDraw.Layer(d);
                var made = Run(d, layer, pat, path, height);
                if (made.Count == 0) throw new ToolStop("Nothing was drawn: the line is too short.");
                var g = ShapesDraw.Group(made, pat.Name + " molding");
                ToolKit.SetTag(g, Tag, pat.Key);
                try { if (ShapesDraw.Editable(target)) g.OrderFrontOf(target); } catch { }
                ShapesDraw.Select(d, new[] { g });
            });
        }
    }
}
