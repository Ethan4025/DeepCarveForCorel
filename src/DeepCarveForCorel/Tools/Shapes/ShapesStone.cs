using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Everything the stone shape builder needs to draw one stone, in inches. Kept in tools.json
    /// ("shapes.builder") as the next stone's starting values, and on every part of a built stone
    /// (tag "DeepCarveShape") so the stone can be opened again for editing.
    /// </summary>
    internal sealed class ShapesStone
    {
        /// <summary>"serp", "halfserp", "roof", "oval" or "flat".</summary>
        public string Top = "serp";
        public double Length = 36, Height = 20;
        /// <summary>How far each top corner sits below the highest point. Flat top: the top corner radii.</summary>
        public double DropL = 1.5, DropR = 1.5;
        /// <summary>How far each side leans in at the top. Flat top: the bottom corner radii.</summary>
        public double TaperL, TaperR;
        /// <summary>Roof top: how far the peak sits right of the middle (negative: left).</summary>
        public double TopOffset;
        public bool LockDrop = true, LockTaper = true;
        public bool Base = true;
        public double BaseLength = 48, BaseHeight = 6;
        /// <summary>The base length follows the die length + <see cref="BaseExtra"/> until the user types one.</summary>
        public bool BaseAuto = true;
        /// <summary>The polished strip along the top of the base (part of the base height). 0 = none.</summary>
        public double Margin;
        public bool Vases;
        public double VaseWidth = 5, VaseHeight = 9;
        public bool Fills = true;
        public bool Live;

        public const double BaseExtra = 12;
        public static readonly string[] Tops = { "serp", "halfserp", "roof", "oval", "flat" };

        /// <summary>The numbers a person types in the panel, by the panel's field names.</summary>
        private static readonly string[] NumberFields =
            { "length", "height", "dropL", "dropR", "taperL", "taperR", "topOffset", "baseLength", "baseHeight", "margin", "vaseWidth", "vaseHeight" };

        [JsonIgnore] public bool Flat => Top == "flat";

        /// <summary>The next stone's starting values: the last ones used, or the defaults.</summary>
        public static ShapesStone Saved() => ToolSettings.Get<ShapesStone>("shapes.builder") ?? new ShapesStone();

        public ShapesStone Copy() => (ShapesStone)MemberwiseClone();

        /// <summary>For the panel: field name → value.</summary>
        public JObject ToJs() => new JObject
        {
            ["top"] = Top, ["length"] = Length, ["height"] = Height, ["dropL"] = DropL, ["dropR"] = DropR,
            ["taperL"] = TaperL, ["taperR"] = TaperR, ["topOffset"] = TopOffset, ["lockDrop"] = LockDrop, ["lockTaper"] = LockTaper,
            ["base"] = Base, ["baseLength"] = BaseLength, ["baseHeight"] = BaseHeight, ["baseAuto"] = BaseAuto, ["margin"] = Margin,
            ["vases"] = Vases, ["vaseWidth"] = VaseWidth, ["vaseHeight"] = VaseHeight, ["fills"] = Fills, ["live"] = Live
        };

        /// <summary>
        /// Reads the panel's values (old stones' tags; they are saved as numbers). Text is read by the one rule of
        /// <see cref="LengthText"/> (12, 1.5). A value that is not a number keeps the starting value and is listed in
        /// <paramref name="errors"/> by field name.
        /// </summary>
        public static ShapesStone FromJs(JObject o, ShapesStone start, Dictionary<string, string> errors)
        {
            var s = (start ?? new ShapesStone()).Copy();
            if (o == null) return s;
            var top = (string)o["top"];
            if (top != null && Tops.Contains(top)) s.Top = top;
            s.LockDrop = Flag(o, "lockDrop", s.LockDrop);
            s.LockTaper = Flag(o, "lockTaper", s.LockTaper);
            s.Base = Flag(o, "base", s.Base);
            s.BaseAuto = Flag(o, "baseAuto", s.BaseAuto);
            s.Vases = Flag(o, "vases", s.Vases);
            s.Fills = Flag(o, "fills", s.Fills);
            s.Live = Flag(o, "live", s.Live);
            foreach (var f in NumberFields)
            {
                var t = o[f];
                if (t == null || t.Type == JTokenType.Null) continue;
                double? v = t.Type == JTokenType.Float || t.Type == JTokenType.Integer ? t.Value<double>() : ToolDialogs.ParseLength((string)t);
                if (v == null || double.IsNaN(v.Value) || double.IsInfinity(v.Value)) { errors[f] = LengthText.Refusal; continue; }
                s.Set(f, Math.Round(v.Value, 4));
            }
            if (s.BaseAuto) s.BaseLength = s.Length + BaseExtra;
            return s;
        }

        private static bool Flag(JObject o, string key, bool fallback)
        {
            var t = o[key];
            return t != null && t.Type == JTokenType.Boolean ? (bool)t : fallback;
        }

        private void Set(string field, double v)
        {
            switch (field)
            {
                case "length": Length = v; break;
                case "height": Height = v; break;
                case "dropL": DropL = v; break;
                case "dropR": DropR = v; break;
                case "taperL": TaperL = v; break;
                case "taperR": TaperR = v; break;
                case "topOffset": TopOffset = v; break;
                case "baseLength": BaseLength = v; break;
                case "baseHeight": BaseHeight = v; break;
                case "margin": Margin = v; break;
                case "vaseWidth": VaseWidth = v; break;
                case "vaseHeight": VaseHeight = v; break;
            }
        }

        /// <summary>What is wrong with these values, by field name (empty when the stone can be drawn).</summary>
        public Dictionary<string, string> Check()
        {
            var e = new Dictionary<string, string>();
            void Need(bool ok, string field, string message) { if (!ok && !e.ContainsKey(field)) e[field] = message; }
            Need(Length > 0, "length", "The length must be more than 0.");
            Need(Height > 0, "height", "The height must be more than 0.");
            foreach (var (f, v) in new[] { ("dropL", DropL), ("dropR", DropR), ("taperL", TaperL), ("taperR", TaperR) })
                Need(v >= 0, f, "Use 0 or more.");
            if (Flat)
            {
                Need(DropL + DropR <= Length, "dropR", "The two top corners are wider than the stone.");
                Need(TaperL + TaperR <= Length, "taperR", "The two bottom corners are wider than the stone.");
                Need(DropL + TaperL <= Height, "taperL", "The left corners are taller than the stone.");
                Need(DropR + TaperR <= Height, "taperR", "The right corners are taller than the stone.");
            }
            else
            {
                if (Top != "halfserp") Need(DropL < Height, "dropL", "The top drop must be less than the height.");
                Need(DropR < Height, "dropR", "The top drop must be less than the height.");
                Need(TaperL + TaperR < Length, "taperR", "The side tapers meet: make them smaller.");
                if (Top == "roof")
                {
                    double half = (Length - TaperL - TaperR) / 2;
                    Need(Math.Abs(TopOffset) < half, "topOffset", "The peak must stay over the stone (less than " + ToolDialogs.Num(half) + " in).");
                }
            }
            if (Base)
            {
                Need(BaseLength > 0, "baseLength", "The base length must be more than 0.");
                Need(BaseHeight > 0, "baseHeight", "The base height must be more than 0.");
                Need(Margin >= 0, "margin", "Use 0 or more.");
                Need(Margin < BaseHeight, "margin", "The margin must be less than the base height.");
                if (Vases)
                {
                    Need(VaseWidth > 0, "vaseWidth", "The vase width must be more than 0.");
                    Need(VaseHeight > 0, "vaseHeight", "The vase height must be more than 0.");
                }
            }
            return e;
        }

        /// <summary>Things worth knowing that do not stop the stone being drawn.</summary>
        public List<string> Warnings()
        {
            var w = new List<string>();
            if (Base && BaseLength < Length) w.Add("The base is shorter than the die.");
            if (Base && Vases && (BaseLength - Length) / 2 < VaseWidth) w.Add("The vases overlap the die: make the base longer or the vases narrower.");
            return w;
        }

        /// <summary>
        /// The stone's parts with the die's bottom-left corner at (0, 0); the base sits below it.
        /// Call only when <see cref="Check"/> found nothing wrong.
        /// </summary>
        public List<ShapesPart> Parts()
        {
            var parts = new List<ShapesPart> { new ShapesPart(ShapesPart.Die, 30, Die()) };
            if (!Base) return parts;
            double bx = (Length - BaseLength) / 2;
            parts.Add(new ShapesPart(ShapesPart.BasePart, 20, Box(bx, -BaseHeight, BaseLength, BaseHeight - Margin)));
            if (Margin > 0) parts.Add(new ShapesPart(ShapesPart.Margin, 30, Box(bx, -Margin, BaseLength, Margin)));
            if (Vases)
            {
                double leftMid = (bx + 0) / 2, rightMid = (Length + bx + BaseLength) / 2;
                parts.Add(new ShapesPart(ShapesPart.VaseLeft, 30, Box(leftMid - VaseWidth / 2, 0, VaseWidth, VaseHeight)));
                parts.Add(new ShapesPart(ShapesPart.VaseRight, 30, Box(rightMid - VaseWidth / 2, 0, VaseWidth, VaseHeight)));
            }
            return parts;
        }

        /// <summary>The whole stone's box around the parts, in the same coordinates as <see cref="Parts"/>.</summary>
        public (double Left, double Bottom, double Right, double Top) Bounds()
        {
            double left = 0, right = Length, bottom = 0, top = Height;
            if (Base)
            {
                double bx = (Length - BaseLength) / 2;
                left = Math.Min(left, bx); right = Math.Max(right, bx + BaseLength); bottom = -BaseHeight;
                if (Vases) top = Math.Max(top, VaseHeight);
            }
            return (left, bottom, right, top);
        }

        private static ShapesPath Box(double x, double y, double w, double h) =>
            new ShapesPath().MoveTo(x, y).LineTo(x + w, y).LineTo(x + w, y + h).LineTo(x, y + h).Close();

        // the die: up the left side, across the top in the chosen style, down the right side
        private ShapesPath Die()
        {
            double w = Length, h = Height;
            if (Flat)
            {
                double tl = DropL, tr = DropR, bl = TaperL, br = TaperR;
                return new ShapesPath().MoveTo(bl, 0).LineTo(w - br, 0).Corner(w, 0, w, br)
                    .LineTo(w, h - tr).Corner(w, h, w - tr, h)
                    .LineTo(tl, h).Corner(0, h, 0, h - tl)
                    .LineTo(0, bl).Corner(0, 0, bl, 0).Close();
            }
            double xl = TaperL, xr = w - TaperR, xm = (xl + xr) / 2;
            double yl = h - DropL, yr = h - DropR;
            var p = new ShapesPath().MoveTo(0, 0);
            switch (Top)
            {
                case "halfserp":
                    // high square left corner, one S-curve down to the right corner
                    p.LineTo(xl, h).CurveTo(xl + (xr - xl) / 2, h, xr - (xr - xl) / 2, yr, xr, yr);
                    break;
                case "roof":
                    p.LineTo(xl, yl).LineTo(xm + TopOffset, h).LineTo(xr, yr);
                    break;
                case "oval":
                    p.LineTo(xl, yl).ArcThrough(xm, h, xr, yr);
                    break;
                default:
                    // serpentine: level at each shoulder, rising in an S to a level crest in the middle
                    double a = (xm - xl) / 2, b = (xr - xm) / 2;
                    p.LineTo(xl, yl).CurveTo(xl + a, yl, xm - a, h, xm, h).CurveTo(xm + b, h, xr - b, yr, xr, yr);
                    break;
            }
            return p.LineTo(w, 0).Close();
        }
    }

    /// <summary>One part of a stone: its name in the drawing, its shop gray (K) and its outline.</summary>
    internal sealed class ShapesPart
    {
        public const string Die = "Die", BasePart = "Base", Margin = "Base margin", VaseLeft = "Vase left", VaseRight = "Vase right";

        public readonly string Name;
        /// <summary>The finish gray: 30 = Polish, 20 = Pitched (the Granite panel reads these).</summary>
        public readonly int K;
        public readonly ShapesPath Path;

        public ShapesPart(string name, int k, ShapesPath path) { Name = name; K = k; Path = path; }
    }
}
