using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Counting Monu-Cad lettering (owner, 2026-12-08: imported lettering counts in Letter count and the proof info bar).
    /// Import Monu-Cad draws each lettering block as filled outlines, not text, and writes the block's words on it
    /// (<see cref="MonuCadDraw.WordsTag"/>, lines split by "\n") and each line's letter height (<see cref="HeightsTag"/>,
    /// for the family name / names / dates guess). The words on the hidden LETTERING_TEXT layer carry no words tag and
    /// are never counted (that layer is hidden and they are left off plots), so nothing is counted twice.
    /// </summary>
    internal static class MonuCadWords
    {
        /// <summary>On each Monu-Cad lettering block: the letter height of each line of its words (inches, ";" between).</summary>
        internal const string HeightsTag = "DeepCarveMonuCadHeights";

        /// <summary>The words of a Monu-Cad lettering block (the shape itself carries them), or null. Never for text.</summary>
        internal static string Of(Shape s)
        {
            if (s == null) return null;
            var w = ToolKit.GetTag(s, MonuCadDraw.WordsTag);
            if (string.IsNullOrWhiteSpace(w)) return null;
            return w.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        }

        /// <summary>The shape or the nearest group around it that is a Monu-Cad lettering block, or null.</summary>
        internal static Shape Owner(Shape s)
        {
            var at = s;
            for (int depth = 0; at != null && depth < 20; depth++)
            {
                if (Of(at) != null) return at;
                try { at = at.ParentGroup; } catch { return null; }
            }
            return null;
        }

        /// <summary>
        /// The Monu-Cad lettering blocks in a shape: the shape itself when it is one, else the blocks in the groups inside
        /// it (never looking inside a block). Only groups are opened, so a plain curve costs one tag read.
        /// </summary>
        internal static void Collect(Shape s, List<Shape> into, int depth = 0)
        {
            if (s == null || depth > 20) return;
            if (Of(s) != null) { into.Add(s); return; }
            if (!ToolKit.IsGroup(s)) return;
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids) Collect(c, into, depth + 1);
        }

        /// <summary>The lines of a block's words with their letter heights (0 when not known), top line first.</summary>
        internal static List<KeyValuePair<string, double>> Lines(Shape s)
        {
            var list = new List<KeyValuePair<string, double>>();
            var words = Of(s);
            if (words == null) return list;
            var lines = words.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var hs = (ToolKit.GetTag(s, HeightsTag) ?? "").Split(';');
            for (int i = 0; i < lines.Count; i++)
            {
                double h = 0;
                if (i < hs.Length) double.TryParse(hs[i], NumberStyles.Float, CultureInfo.InvariantCulture, out h);
                list.Add(new KeyValuePair<string, double>(lines[i], Math.Max(0, h)));
            }
            return list;
        }
    }
}
