using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DeepCarve.Corel.Tools
{
    /// <summary>The letters on a page for one lettering role, against the shop's limit for it.</summary>
    internal sealed class WindowRoleCount
    {
        public string role, label;
        public int letters;
        public int? limit;
        /// <summary>"Fits" or "Over by 7" when a limit is set; null when there is no limit (only the count shows).</summary>
        public string word, cls;
    }

    /// <summary>Letter count by role (owner, 2026-12-06: in version 1; no limits by default).</summary>
    internal static class WindowCounts
    {
        /// <summary>The roles the window shows: family name, names and dates (dates count with names), epitaph.</summary>
        public static readonly string[] Roles = { "family", "names", "epitaph" };
        public static readonly string[] Labels = { "Family name", "Names and dates", "Epitaph" };

        /// <summary>The settings that hold the limits (empty or 0: no limit).</summary>
        public const string LimitFamily = "lettering.limit-family", LimitNames = "lettering.limit-names", LimitEpitaph = "lettering.limit-epitaph";
        public static readonly string[] LimitKeys = { LimitFamily, LimitNames, LimitEpitaph };

        /// <summary>A role tag value ("family", "names", "dates", "epitaph") as the window's role, or null.</summary>
        public static string RoleOf(string tag)
        {
            switch ((tag ?? "").Trim().ToLowerInvariant())
            {
                case "family": case "familyname": case "family name": return "family";
                case "names": case "name": case "dates": case "date": return "names";
                case "epitaph": return "epitaph";
                default: return null;
            }
        }

        /// <summary>
        /// The count per role from (role tag, letters) pairs, with the limits by role (missing or 0: no limit, no color).
        /// Lines with no role are left out.
        /// </summary>
        public static List<WindowRoleCount> Summarize(IEnumerable<KeyValuePair<string, int>> lines, IDictionary<string, double> limits)
        {
            var sums = Roles.ToDictionary(r => r, r => 0);
            foreach (var l in lines ?? Enumerable.Empty<KeyValuePair<string, int>>())
            {
                var r = RoleOf(l.Key);
                if (r != null) sums[r] += Math.Max(0, l.Value);
            }
            var list = new List<WindowRoleCount>();
            for (int i = 0; i < Roles.Length; i++)
            {
                var r = Roles[i];
                double lim = 0;
                if (limits != null) limits.TryGetValue(r, out lim);
                var c = new WindowRoleCount { role = r, label = Labels[i], letters = sums[r], limit = lim >= 1 ? (int?)Math.Round(lim) : null };
                if (c.limit.HasValue)
                {
                    var w = c.letters > c.limit.Value ? WindowStatus.Of("Over by " + (c.letters - c.limit.Value).ToString(CultureInfo.InvariantCulture)) : WindowStatus.Of("Fits");
                    c.word = w.word; c.cls = w.cls;
                }
                list.Add(c);
            }
            return list;
        }
    }

    /// <summary>What the Contour tab starts with and checks (the last values used, else the shop's Contour size).</summary>
    internal static class WindowContour
    {
        public static readonly string[] Corners = { "Square", "Round", "Bevel" };

        /// <summary>Remembered on this PC (the Contour tool's keys) plus Keep the original (new, in version 1).</summary>
        public const string KeepKey = "lines.contour-keep";

        /// <summary>The size to show: the last one used when it is usable, else the shop's size (from LinesTools.Contour).</summary>
        public static double StartSize(double? last, double shop, double max)
        {
            if (last.HasValue && !double.IsNaN(last.Value) && last.Value != 0 && Math.Abs(last.Value) <= max) return last.Value;
            return shop;
        }

        public static string Corner(string remembered) =>
            Corners.FirstOrDefault(c => c.Equals((remembered ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? Corners[0];

        /// <summary>Null when the size can be used, else what to type instead.</summary>
        public static string CheckSize(double size, double max)
        {
            if (size == 0) return "Type a size other than 0: a plain number grows the shapes, a minus sign shrinks them.";
            if (Math.Abs(size) > max + 1e-9) return "Type a contour size between -" + WindowUnits.Format(max, WindowUnits.Inch) + " and " + WindowUnits.Format(max, WindowUnits.Inch) + " in.";
            return null;
        }
    }
}
