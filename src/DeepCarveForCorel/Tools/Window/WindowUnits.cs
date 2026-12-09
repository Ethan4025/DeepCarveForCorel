using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>A page size of the window's preset drop-down ("Shop proof 11 x 8.5 in"), or the Fit page to artwork entry.</summary>
    internal sealed class WindowPreset
    {
        public string Name;
        public double W, H;
        public bool Fit;
    }

    /// <summary>
    /// Numbers typed in the DeepCarve window's boxes, and the small sums the window does. Pure (no drawing): self-tested.
    /// Lengths are inches; a box takes whole numbers and decimals only: 12, 1.5, .5 or 1.5" (<see cref="LengthText"/>).
    /// Percent boxes take 90 or 90 %; angle boxes 12 or 12° (or 12 deg).
    /// </summary>
    internal static class WindowUnits
    {
        public const string Inch = "in", Percent = "%", Degree = "°", Point = "pt", Plain = "";

        /// <summary>
        /// Reads a typed value for a box of this unit. False with <paramref name="error"/> in plain words when it is not a
        /// number. The value is not range-checked here (see <see cref="Check"/>).
        /// Every box takes the one rule of <see cref="LengthText"/> (owner, Q4 / B36): whole numbers and decimals like 12
        /// or 1.5. A length box also takes an inch mark (1.5"); a percent box 90 %, an angle box 12° or 12 deg, a point box
        /// 12 pt. Fractions, feet, mm and cm are refused.
        /// </summary>
        public static bool TryParse(string text, string unit, out double value, out string error)
        {
            value = 0; error = null;
            var t = (text ?? "").Trim();
            var low = t.ToLowerInvariant();
            if (unit == Percent) t = t.TrimEnd('%').Trim();
            else if (unit == Degree)
            {
                if (low.EndsWith("degrees", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 7);
                else if (low.EndsWith("deg", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 3);
                t = t.TrimEnd().TrimEnd('°', 'º').Trim();
            }
            else if (unit == Point && low.EndsWith("pt", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 2).Trim();
            if (unit != Inch && t.EndsWith("\"", StringComparison.Ordinal)) t = "";   // the inch mark only on a length box
            var v = LengthText.Parse(t);
            if (v == null) { error = unit == Inch ? LengthText.Refusal : "Type a number like 12."; return false; }
            value = v.Value;
            return true;
        }

        /// <summary>Null when <paramref name="v"/> lies in [min, max], else "Type a width between 0.01 and 500 in."</summary>
        public static string Check(double v, double min, double max, string what, string unit)
        {
            if (v >= min - 1e-9 && v <= max + 1e-9) return null;
            return "Type " + Article(what) + " " + what + " between " + Format(min, unit) + " and " + Format(max, unit) + Suffix(unit) + ".";
        }

        private static string Article(string what) => what.Length > 0 && "aeiou".IndexOf(char.ToLowerInvariant(what[0])) >= 0 ? "an" : "a";

        private static string Suffix(string unit)
        {
            switch (unit)
            {
                case Inch: return " in";
                case Percent: return " %";
                case Degree: return "°";
                case Point: return " pt";
                default: return "";
            }
        }

        /// <summary>A value as the box shows it: inches up to 3 decimals, percent with none, degrees with one.</summary>
        public static string Format(double v, string unit)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "";
            switch (unit)
            {
                case Percent: return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
                case Degree: return Math.Round(v, 1).ToString("0.0", CultureInfo.InvariantCulture);
                case Point: return Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);
                default: return Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>A number for JSON: rounded, never NaN or Infinity (null instead).</summary>
        public static double? Json(double? v, int decimals = 4)
        {
            if (v == null || double.IsNaN(v.Value) || double.IsInfinity(v.Value)) return null;
            return Math.Round(v.Value, decimals);
        }

        // ------------------------------------------------------------------ the 9-point anchor

        /// <summary>The anchor cells in reading order: 0 top left .. 4 middle .. 8 bottom right.</summary>
        private static readonly cdrReferencePoint[] Cells =
        {
            cdrReferencePoint.cdrTopLeft, cdrReferencePoint.cdrTopMiddle, cdrReferencePoint.cdrTopRight,
            cdrReferencePoint.cdrMiddleLeft, cdrReferencePoint.cdrCenter, cdrReferencePoint.cdrMiddleRight,
            cdrReferencePoint.cdrBottomLeft, cdrReferencePoint.cdrBottomMiddle, cdrReferencePoint.cdrBottomRight
        };

        /// <summary>The anchor the window starts with: bottom middle (a stone stands on its base).</summary>
        public const int DefaultAnchor = 7;

        /// <summary>A cell (0..8) as CorelDRAW's reference point; panels always size from the middle.</summary>
        public static cdrReferencePoint ToRef(int cell, bool panel = false) =>
            panel ? cdrReferencePoint.cdrCenter : Cells[cell >= 0 && cell < 9 ? cell : DefaultAnchor];

        /// <summary>The anchor point of a box (left, bottom, width, height in inches) for a cell.</summary>
        public static (double X, double Y) AnchorOf(int cell, double left, double bottom, double w, double h)
        {
            if (cell < 0 || cell > 8) cell = DefaultAnchor;
            int col = cell % 3, row = cell / 3;
            return (left + w * col / 2.0, bottom + h * (2 - row) / 2.0);
        }

        // ------------------------------------------------------------------ keep proportions

        /// <summary>The new size when W or H is typed: with the lock on, the other side follows; off, it stays.</summary>
        public static (double W, double H) Keep(double oldW, double oldH, double? newW, double? newH, bool keep)
        {
            double w = newW ?? oldW, h = newH ?? oldH;
            if (!keep) return (w, h);
            if (newW.HasValue && !newH.HasValue && oldW > 1e-9) h = oldH * w / oldW;
            else if (newH.HasValue && !newW.HasValue && oldH > 1e-9) w = oldW * h / oldH;
            return (w, h);
        }

        // ------------------------------------------------------------------ page presets

        /// <summary>The page sizes the drop-down starts with (owner, 2026-12-06), then Fit page to artwork.</summary>
        public static readonly string[] DefaultPresets = { "Shop proof 11 x 8.5 in", "Letter 8.5 x 11 in", "Tabloid 11 x 17 in", "Fit page to artwork" };

        public const string FitName = "Fit page to artwork";
        public const string Custom = "Custom";

        private static readonly Regex Size = new Regex(@"(\d+(?:\.\d+)?)\s*[x×]\s*(\d+(?:\.\d+)?)\s*(in|inch|inches|""|mm)?\s*$", RegexOptions.IgnoreCase);

        /// <summary>One row of the presets setting, or null for a row that names no size.</summary>
        public static WindowPreset ParsePreset(string row)
        {
            var t = (row ?? "").Trim();
            if (t.Length == 0) return null;
            if (t.Equals(FitName, StringComparison.OrdinalIgnoreCase) || t.StartsWith("Fit page", StringComparison.OrdinalIgnoreCase))
                return new WindowPreset { Name = FitName, Fit = true };
            var m = Size.Match(t);
            if (!m.Success) return null;
            double w = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), h = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (m.Groups[3].Value.Equals("mm", StringComparison.OrdinalIgnoreCase)) { w /= 25.4; h /= 25.4; }
            if (w <= 0 || h <= 0 || w > 1000 || h > 1000) return null;
            return new WindowPreset { Name = t, W = w, H = h };
        }

        public static List<WindowPreset> Presets(IEnumerable<string> rows) =>
            (rows ?? DefaultPresets).Select(ParsePreset).Where(p => p != null).ToList();

        /// <summary>The preset a page size matches (to 0.001 in, either way round), else "Custom".</summary>
        public static string MatchPreset(IEnumerable<WindowPreset> presets, double w, double h)
        {
            foreach (var p in presets ?? Enumerable.Empty<WindowPreset>())
            {
                if (p.Fit) continue;
                if ((Math.Abs(p.W - w) < 0.001 && Math.Abs(p.H - h) < 0.001) || (Math.Abs(p.W - h) < 0.001 && Math.Abs(p.H - w) < 0.001)) return p.Name;
            }
            return Custom;
        }

        // ------------------------------------------------------------------ font styles

        /// <summary>
        /// A font's style name (as Windows lists it: "Demi Bold Italic", "Extra Black", "Book") as CorelDRAW's style.
        /// False for a name it can't place (it is reported, never quietly set to Normal).
        /// </summary>
        public static bool TryStyle(string name, out cdrFontStyle style)
        {
            style = cdrFontStyle.cdrNormalFontStyle;
            var n = Regex.Replace((name ?? "").ToLowerInvariant(), @"[\s\-_]+", "");
            if (n.Length == 0) return false;
            bool italic = false;
            foreach (var it in new[] { "italic", "oblique", "kursiv" })
            {
                if (n.EndsWith(it, StringComparison.Ordinal)) { italic = true; n = n.Substring(0, n.Length - it.Length); break; }
            }
            if (n.Length == 0) n = "regular";
            string weight;
            switch (n)
            {
                case "thin": case "hairline": weight = "thin"; break;
                case "extralight": case "ultralight": weight = "extralight"; break;
                case "light": weight = "light"; break;
                case "regular": case "normal": case "book": case "roman": case "plain": case "standard": weight = "normal"; break;
                case "medium": weight = "medium"; break;
                case "semibold": case "demibold": case "demi": weight = "semibold"; break;
                case "bold": weight = "bold"; break;
                case "extrabold": case "ultrabold": case "heavy": weight = "extrabold"; break;
                case "black": case "extrablack": case "ultrablack": case "fat": weight = "heavy"; break;
                default: return false;
            }
            switch (weight)
            {
                case "thin": style = italic ? cdrFontStyle.cdrThinItalicFontStyle : cdrFontStyle.cdrThinFontStyle; break;
                case "extralight": style = italic ? cdrFontStyle.cdrExtraLightItalicFontStyle : cdrFontStyle.cdrExtraLightFontStyle; break;
                case "light": style = italic ? cdrFontStyle.cdrLightItalicFontStyle : cdrFontStyle.cdrLightFontStyle; break;
                case "medium": style = italic ? cdrFontStyle.cdrMediumItalicFontStyle : cdrFontStyle.cdrMediumFontStyle; break;
                case "semibold": style = italic ? cdrFontStyle.cdrSemiBoldItalicFontStyle : cdrFontStyle.cdrSemiBoldFontStyle; break;
                case "bold": style = italic ? cdrFontStyle.cdrBoldItalicFontStyle : cdrFontStyle.cdrBoldFontStyle; break;
                case "extrabold": style = italic ? cdrFontStyle.cdrExtraBoldItalicFontStyle : cdrFontStyle.cdrExtraBoldFontStyle; break;
                case "heavy": style = italic ? cdrFontStyle.cdrHeavyItalicFontStyle : cdrFontStyle.cdrHeavyFontStyle; break;
                default: style = italic ? cdrFontStyle.cdrItalicFontStyle : cdrFontStyle.cdrNormalFontStyle; break;
            }
            return true;
        }

        /// <summary>CorelDRAW's style in words ("Bold Italic"); null for mixed.</summary>
        public static string StyleWords(cdrFontStyle s)
        {
            switch (s)
            {
                case cdrFontStyle.cdrNormalFontStyle: return "Regular";
                case cdrFontStyle.cdrItalicFontStyle: return "Italic";
                case cdrFontStyle.cdrBoldFontStyle: return "Bold";
                case cdrFontStyle.cdrBoldItalicFontStyle: return "Bold Italic";
                case cdrFontStyle.cdrThinFontStyle: return "Thin";
                case cdrFontStyle.cdrThinItalicFontStyle: return "Thin Italic";
                case cdrFontStyle.cdrExtraLightFontStyle: return "Extra Light";
                case cdrFontStyle.cdrExtraLightItalicFontStyle: return "Extra Light Italic";
                case cdrFontStyle.cdrLightFontStyle: return "Light";
                case cdrFontStyle.cdrLightItalicFontStyle: return "Light Italic";
                case cdrFontStyle.cdrMediumFontStyle: return "Medium";
                case cdrFontStyle.cdrMediumItalicFontStyle: return "Medium Italic";
                case cdrFontStyle.cdrSemiBoldFontStyle: return "Semi Bold";
                case cdrFontStyle.cdrSemiBoldItalicFontStyle: return "Semi Bold Italic";
                case cdrFontStyle.cdrExtraBoldFontStyle: return "Extra Bold";
                case cdrFontStyle.cdrExtraBoldItalicFontStyle: return "Extra Bold Italic";
                case cdrFontStyle.cdrHeavyFontStyle: return "Black";
                case cdrFontStyle.cdrHeavyItalicFontStyle: return "Black Italic";
                default: return null;
            }
        }

        /// <summary>The style name the list shows for a style, out of the font's own names (first one that maps to it).</summary>
        public static string NameIn(IEnumerable<string> names, cdrFontStyle s)
        {
            foreach (var n in names ?? Enumerable.Empty<string>())
                if (TryStyle(n, out var x) && x == s) return n;
            return StyleWords(s);
        }

        // ------------------------------------------------------------------ text shape matrix

        /// <summary>Width % and slant (degrees) of a text from its matrix (d11, d12, d21, d22): 100 % and 0° when plain.</summary>
        public static (double WidthPct, double Slant) WidthAndSlant(double d11, double d12, double d21, double d22)
        {
            double sx = Math.Sqrt(d11 * d11 + d21 * d21);
            if (sx < 1e-9) return (100, 0);
            double det = d11 * d22 - d12 * d21;
            double sy = det / sx;
            double shear = (d11 * d12 + d21 * d22) / (sx * sx);
            if (Math.Abs(sy) < 1e-9) return (100, 0);
            double width = sx / Math.Abs(sy) * 100.0;
            double slant = Math.Atan(shear * sx / Math.Abs(sy)) * 180.0 / Math.PI;
            return (width, slant);
        }
    }
}
