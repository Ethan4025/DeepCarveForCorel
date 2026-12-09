using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The one rule for a typed length or size (owner, Q4 / B36, 2026-12-07): whole numbers and decimals only, like 12 or
    /// 1.5, in inches. A leading dot (.5), a minus sign (for offsets and positions; each box checks its own range), spaces
    /// around it and an inch mark after it (1.5") are taken. Fractions (1 1/2), feet and inches (3'6"), units (mm, cm,
    /// in), commas and anything else are refused with <see cref="Refusal"/>. The page's copy of this rule is
    /// ui\common\length.js (DCLength); keep the two the same. Saved values are numbers and are not read through here.
    /// Granite sizes in the Shape Builder have their own wider rule (<see cref="Granite"/>, owner Q12).
    /// </summary>
    internal static class LengthText
    {
        /// <summary>The one plain message for a typed size that is not a number.</summary>
        public const string Refusal = "Type a number like 1.5.";

        private static readonly Regex Plain = new Regex(@"^-?(\d+\.?\d*|\.\d+)$", RegexOptions.CultureInvariant);

        /// <summary>The number typed, or null when it is not a whole number or a decimal.</summary>
        public static double? Parse(string text)
        {
            var t = (text ?? "").Trim();
            if (t.Length > 0 && (t[t.Length - 1] == '"' || t[t.Length - 1] == '”' || t[t.Length - 1] == '″')) t = t.Substring(0, t.Length - 1).TrimEnd();
            if (t.Length == 0 || !Plain.IsMatch(t)) return null;
            if (!double.TryParse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) return null;
            if (double.IsNaN(v) || double.IsInfinity(v)) return null;
            return v;
        }

        /// <summary>True with the number, or false with <see cref="Refusal"/>.</summary>
        public static bool TryParse(string text, out double value, out string error)
        {
            var v = Parse(text);
            value = v ?? 0;
            error = v == null ? Refusal : null;
            return v != null;
        }

        /// <summary>The message for a granite size that cannot be read (<see cref="Granite"/>).</summary>
        public const string GraniteRefusal = "Type inches like 36 or 36 1/2, or feet and inches like 3-6 or 3' 6\".";

        private static readonly Regex GIn = new Regex(@"^(\d+\.?\d*|\.\d+)(?:\s+(\d+)/(\d+))?$", RegexOptions.CultureInvariant);
        private static readonly Regex GFr = new Regex(@"^(\d+)/(\d+)$", RegexOptions.CultureInvariant);
        private static readonly Regex GFt = new Regex(@"^(\d+\.?\d*|\.\d+)\s*'(.*)$", RegexOptions.CultureInvariant);
        private static readonly Regex GDash = new Regex(@"^(\d+)\s*-\s*(.+)$", RegexOptions.CultureInvariant);
        private static readonly Regex Whole = new Regex(@"^\d+$", RegexOptions.CultureInvariant);

        private static double? Num(string s)
            => double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && !double.IsInfinity(v) ? v : (double?)null;

        // inches with an optional fraction after a whole number (a bare fraction only when bare is true); null when not
        private static double? InchPart(string t, bool bare)
        {
            var m = GIn.Match(t);
            if (m.Success)
            {
                var v = Num(m.Groups[1].Value);
                if (v == null) return null;
                if (m.Groups[2].Success)
                {
                    var n = Num(m.Groups[2].Value) ?? 0; var d = Num(m.Groups[3].Value) ?? 0;
                    if (!Whole.IsMatch(m.Groups[1].Value) || d == 0 || n >= d) return null;
                    v += n / d;
                }
                return v;
            }
            if (bare && (m = GFr.Match(t)).Success)
            {
                var n = Num(m.Groups[1].Value) ?? 0; var d = Num(m.Groups[2].Value) ?? 0;
                return d != 0 && n < d ? n / d : (double?)null;
            }
            return null;
        }

        /// <summary>
        /// A granite size typed in the Shape Builder (owner Q12, 2026-12-07), in inches, or null. Takes inches (36, 36.5,
        /// 36 1/2, 1/2, 36") and feet and inches, feet first (3', 3'6, 3' 6", 1' - 6", and with a dash 1-8, 2-6, 3-4); the
        /// inches after feet are under 12. Negative sizes, letters, units and a dash before a fraction alone (1-1/2) are
        /// refused. The page's copy is DCLength.parseGranite (ui\common\length.js); keep the two the same.
        /// </summary>
        public static double? Granite(string text)
        {
            var t = (text ?? "").Trim().Replace('‘', '\'').Replace('’', '\'').Replace('′', '\'').Replace('`', '\'')
                                     .Replace('“', '"').Replace('”', '"').Replace('″', '"');
            if (t.EndsWith("\"", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 1).TrimEnd();
            if (t.Length == 0 || t.IndexOf('"') >= 0) return null;
            var m = GFt.Match(t);
            if (m.Success)
            {
                var ft = Num(m.Groups[1].Value); var rest = m.Groups[2].Value.Trim();
                if (ft == null) return null;
                if (rest.Length == 0) return ft * 12;
                if (!Whole.IsMatch(m.Groups[1].Value)) return null;   // decimal feet only alone (2.5')
                if (rest.StartsWith("-", StringComparison.Ordinal)) rest = rest.Substring(1).TrimStart();
                var inch = InchPart(rest, true);
                return inch == null || inch >= 12 ? null : ft * 12 + inch;
            }
            if (t.IndexOf('\'') >= 0) return null;
            m = GDash.Match(t);
            if (m.Success)
            {
                var inch = InchPart(m.Groups[2].Value.Trim(), false);
                return inch == null || inch >= 12 ? null : Num(m.Groups[1].Value) * 12 + inch;
            }
            return InchPart(t, true);
        }

        /// <summary>Run by tools\check-build.ps1: the problems found (empty when all is well).</summary>
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            // granite sizes (the same examples as DCLength.selfTest in ui\common\length.js)
            void GTake(string text, double want)
            {
                var v = Granite(text);
                if (v == null || Math.Abs(v.Value - want) > 1e-9) fails.Add("granite size \"" + text + "\" should read as " + want.ToString(CultureInfo.InvariantCulture) + " but reads as " + (v == null ? "refused" : v.Value.ToString(CultureInfo.InvariantCulture)));
            }
            GTake("36", 36); GTake("36.5", 36.5); GTake("36 1/2", 36.5); GTake("36 1/2\"", 36.5); GTake("36\"", 36); GTake(".5", 0.5); GTake("1/2", 0.5);
            GTake("1' - 6\"", 18); GTake("1'6\"", 18); GTake("1' 6", 18); GTake("1'-6", 18); GTake("1-8", 20); GTake("2-6", 30); GTake("3-4", 40); GTake("3'", 36);
            GTake("3'6", 42); GTake("3' 6 1/2\"", 42.5); GTake("2-6 1/2", 30.5); GTake("2-6.5", 30.5); GTake("1 - 8", 20); GTake("2.5'", 30); GTake("3’ 6”", 42);
            GTake("0-11", 11); GTake("  24  ", 24);
            foreach (var bad in new[] { "", "\"", "1-13", "1-12", "1'12", "-1", "-36", "-1-6", "1--6", "abc", "36in", "2 ft", "12mm", "3 ft 6 in",
                                        "1-1/2", "3/2", "1/0", "36 3/2", "36.5 1/2", "1.5-6", "2.5'6", "1,5", "3'-", "3-", "3'6\"6", "1e3", "+1", "x-6", "3''6" })
            {
                var v = Granite(bad);
                if (v != null) fails.Add("granite size \"" + bad + "\" should be refused but reads as " + v.Value.ToString(CultureInfo.InvariantCulture));
            }
            void Take(string text, double want)
            {
                var v = Parse(text);
                if (v == null || Math.Abs(v.Value - want) > 1e-9) fails.Add("\"" + text + "\" should read as " + want.ToString(CultureInfo.InvariantCulture) + " but reads as " + (v == null ? "refused" : v.Value.ToString(CultureInfo.InvariantCulture)));
            }
            void Refuse(string text)
            {
                var v = Parse(text);
                if (v != null) fails.Add("\"" + text + "\" should be refused but reads as " + v.Value.ToString(CultureInfo.InvariantCulture));
            }
            Take("12", 12); Take("1.5", 1.5); Take(".5", 0.5); Take("  1.5  ", 1.5); Take("1.5\"", 1.5); Take("1.5 \"", 1.5);
            Take("1.5”", 1.5); Take("0", 0); Take("-0.25", -0.25); Take("36.", 36); Take("007", 7);
            foreach (var bad in new[] { "", "   ", "\"", "1 1/2", "1/2", "1-1/2", "3'6\"", "3'", "2 ft", "12mm", "2.5 cm", "1.5 in", "1,5",
                                        "1,250", "abc", "1.2.3", "+1", "1e3", "--1", ".", "-", "1 .5", "0x10", "NaN", "Infinity", "1.5\"\"" })
                Refuse(bad);
            if (!TryParse("1 1/2", out _, out var e) && e != Refusal) fails.Add("the refusal is not \"" + Refusal + "\"");
            // string.Equals, not != : a const compared with a literal is decided by the compiler (warning CS0162)
            if (!string.Equals(Refusal, "Type a number like 1.5.", StringComparison.Ordinal)) fails.Add("the refusal changed");
            return fails;
        }
    }
}
