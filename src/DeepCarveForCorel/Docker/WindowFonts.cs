using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Markup;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel
{
    /// <summary>The styles a font family has (Windows' own names, e.g. "Demi Bold Italic"), cached per family.</summary>
    internal static class WindowFonts
    {
        private static readonly Dictionary<string, List<string>> Cache = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private static List<string> _all;

        /// <summary>The font's style names that CorelDRAW can set (others are left out and logged once).</summary>
        public static List<string> Styles(string family)
        {
            if (string.IsNullOrWhiteSpace(family)) return new List<string>();
            if (Cache.TryGetValue(family, out var hit)) return hit;
            var names = new List<string>();
            try
            {
                var fam = new System.Windows.Media.FontFamily(family);
                var en = XmlLanguage.GetLanguage("en-us");
                foreach (var tf in fam.FamilyTypefaces)
                {
                    string n = null;
                    try { if (tf.AdjustedFaceNames.TryGetValue(en, out var x)) n = x; } catch { }
                    if (n == null) { try { n = tf.AdjustedFaceNames.Values.FirstOrDefault(); } catch { } }
                    if (string.IsNullOrWhiteSpace(n)) continue;
                    if (WindowUnits.TryStyle(n, out _)) { if (!names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n); }
                    else Log.Write("window: style \"" + n + "\" of " + family + " has no CorelDRAW style; left out");
                }
            }
            catch (Exception ex) { Log.Write("window: styles of " + family + " not read: " + ex.Message); }
            if (names.Count == 0) names.Add("Regular");
            Cache[family] = names;
            return names;
        }

        /// <summary>Every font CorelDRAW lists (sent to the page once, the first time it asks).</summary>
        public static List<string> All()
        {
            if (_all != null) return _all;
            var list = new List<string>();
            try { if (ToolKit.App != null) foreach (object f in ToolKit.App.FontList) if (f != null) list.Add(f.ToString()); }
            catch (Exception ex) { Log.Write("window: font list not read: " + ex.Message); }
            var sorted = list.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            // owner, 2026-12-08: an empty list (CorelDRAW not ready) is not kept, so the next ask reads it again
            if (sorted.Count > 0) _all = sorted;
            return sorted;
        }
    }
}
