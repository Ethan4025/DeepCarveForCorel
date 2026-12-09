using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Letter heights read from the installed font files (WPF), without touching the drawing. Used only for the
    /// lettering panel's "cap height now" read-out; sizing itself measures the real lettering in CorelDRAW.
    /// </summary>
    internal static class TextFontMetrics
    {
        private static HashSet<string> _families;

        /// <summary>
        /// Height of <paramref name="ch"/> drawn at <paramref name="emInches"/> (the font size in inches), or null
        /// when the font is not installed under that name or has no such character.
        /// </summary>
        internal static double? GlyphHeight(string family, bool bold, bool italic, char ch, double emInches)
        {
            if (string.IsNullOrWhiteSpace(family) || emInches <= 0 || !Installed(family)) return null;
            // owner, 2026-12-08: a font installed for this Windows user only comes from that user's fonts folder
            var face = new Typeface(LetteringFonts.UserFamily(family) ?? new FontFamily(family), italic ? FontStyles.Italic : FontStyles.Normal,
                bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
            if (!face.TryGetGlyphTypeface(out var glyphs)) return null;
            if (!glyphs.CharacterToGlyphMap.TryGetValue(ch, out ushort index)) return null;
            var outline = glyphs.GetGlyphOutline(index, emInches, emInches);
            if (outline == null || outline.Bounds.IsEmpty) return null;
            return outline.Bounds.Height;
        }

        private static bool Installed(string family)
        {
            if (_families == null)
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (var f in Fonts.SystemFontFamilies)
                        foreach (var n in f.FamilyNames.Values.Concat(new[] { f.Source })) names.Add(n);
                }
                catch (Exception ex) { Log.Write("tools: font list not read: " + ex.Message); }
                _families = names;
            }
            // owner, 2026-12-08: also the fonts installed for this Windows user only (not in WPF's system list)
            return _families.Contains(family) || LetteringFonts.UserFamily(family) != null;
        }
    }
}
