using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    // FillsGranite, part: granite on text (artistic and paragraph): letters of several fills, finish keys, graying letters.
    internal static partial class FillsGranite
    {
        // ------------------------------------------------------------------ text (artistic and paragraph)
        // A text takes granite like any shape (it stays text: never converted to curves). A text whose letters have
        // more than one fill (a gold cross in a gray name) is handled run by run: only the letters in a finish gray or
        // a granite picture change, letters with their own color keep it.

        /// <summary>A text's runs of one fill each that have letters in them, when there are two or more fills; else null.</summary>
        public static List<TextRange> MixedRuns(Shape s)
        {
            if (!ToolKit.IsText(s)) return null;
            try
            {
                var list = new List<TextRange>();
                foreach (TextRange r in s.Text.Story.EnumRanges(cdrTextPropertySet.cdrTextPropertyFill))
                {
                    string t = null;
                    try { t = r.Text; } catch { }
                    if ((t ?? "").Any(ch => !char.IsWhiteSpace(ch))) list.Add(r);
                }
                return list.Count > 1 ? list : null;
            }
            catch { return null; }
        }

        /// <summary>The finish key of a plain gray or finish shade fill (0..100), or -1 (<see cref="ToolKit.GrayK(Fill)"/>: the
        /// blue shades read as their finish's key too).</summary>
        public static int FillK(Fill fill) => ToolKit.GrayK(fill);

        /// <summary>
        /// The shape's finish key (K), or -1. A text with letters of several fills is judged by its granite letters: the key
        /// of its first letters in a finish shade (10-50, gray or blue); else -1 when letters show a granite picture; else its
        /// first letters in Lettering (K100) or White (K0); else its first gray letters. So a name in the Polished shade after
        /// "In loving memory of" in K100 cut letters reads as Polish, and a granite name next to a K100 date reads as granite.
        /// </summary>
        public static int ShapeK(Shape s)
        {
            var runs = MixedRuns(s);
            if (runs == null) return ToolKit.GrayK(s);
            int plain = -1, first = -1;
            bool picture = false;
            foreach (var r in runs)
            {
                Fill fill;
                try { fill = r.Fill; } catch { continue; }
                if (IsGranitePicture(fill)) { picture = true; continue; }
                int k = FillK(fill);
                if (k < 0) continue;
                var f = FillsFinish.FromK(k);
                if (f != null && !FillsFinish.IsPlain(f.Value)) return k;
                if (f != null && plain < 0) plain = k;
                if (first < 0) first = k;
            }
            if (picture) return -1;
            return plain >= 0 ? plain : first;
        }

        /// <summary>A granite picture fill: a bitmap pattern made from a finish's library file (Polish.fil, Frost.fil...), not a leaf picture or swatch.</summary>
        public static bool IsGranitePicture(Fill fill)
        {
            try { return fill.Type == cdrFillType.cdrPatternFill && FillsFinish.FromFileName(FileOfFill(fill)) != null; }
            catch { return false; }
        }

        // the fills that take granite: the shape's own, or a mixed text's letters in gray <paramref name="k"/> or a granite picture
        private static List<Fill> GraniteFills(Shape s, int k)
        {
            var runs = MixedRuns(s);
            if (runs == null) return new List<Fill> { s.Fill };
            var list = new List<Fill>();
            foreach (var r in runs)
            {
                try
                {
                    var fill = r.Fill;
                    if (IsGranitePicture(fill) || FillK(fill) == k) list.Add(fill);
                }
                catch { }
            }
            return list;
        }

        /// <summary>True when a text with letters of several fills has letters that take this finish (letters in its gray or a granite picture); true for any other shape.</summary>
        public static bool HasGraniteLetters(Shape s, GraniteFinish f) => MixedRuns(s) == null || GraniteFills(s, FillsFinish.K(f)).Count > 0;

        /// <summary>
        /// Gives a shape a plain gray. In a text with letters of several fills only the granite letters change: letters in
        /// the text's own gray (<see cref="ShapeK"/>), in a finish gray (K10-K50) or showing a granite picture. Lettering
        /// (K100) and White (K0) letters next to granite letters keep their gray (plotting and stencils need it), and
        /// letters with their own color keep it.
        /// </summary>
        /// <param name="plainGray">True for an old drawing's plain-gray stain (Gray K50, Dark Gray K80...): it stays that plain
        /// K gray, never a finish shade. False when <paramref name="k"/> means a finish (its shade in the table in use).</param>
        public static void GrayTo(Shape s, int k, bool plainGray = false)
        {
            var runs = MixedRuns(s);
            Func<Color> color = () => plainGray ? ToolKit.Gray(k) : ToolKit.Shade(k);
            if (runs == null) { s.Fill.ApplyUniformFill(color()); return; }
            int from = ShapeK(s);
            foreach (var r in runs)
            {
                try
                {
                    var fill = r.Fill;
                    int fk = FillK(fill);
                    bool finishGray = fk >= 0 && FillsFinish.FromK(fk) is GraniteFinish ff && !FillsFinish.IsPlain(ff);
                    if (IsGranitePicture(fill) || finishGray || (fk >= 0 && fk == from)) fill.ApplyUniformFill(color());
                }
                catch (Exception ex) { Log.Write("tools: granite: a run of letters kept its fill: " + ex.Message); }
            }
        }
    }
}
