using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// One selected object as the spacing and panel tools see it: its box and, for lettering, where the
    /// cap height of the first line and the baselines are (the shop measures lettering by those, not by
    /// the box, so descenders and accents do not change the spacing). Inches. Moving keeps the numbers in step.
    /// </summary>
    internal sealed class PanelsItem
    {
        public Shape Shape;
        public bool IsText;
        public double Left, Right, Top, Bottom;
        /// <summary>Top of a capital H on the first line (the box top for other objects).</summary>
        public double CapTop;
        /// <summary>Baseline of the first and of the last line (the box bottom for other objects).</summary>
        public double FirstBase, LastBase;

        public double CenterX => (Left + Right) / 2;
        public double CenterY => (Top + Bottom) / 2;
        /// <summary>Cap height of the first line (0 for other objects).</summary>
        public double CapHeight => IsText ? CapTop - FirstBase : 0;

        public void Move(double dx, double dy)
        {
            if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return;
            Shape.Move(dx, dy);
            Left += dx; Right += dx;
            Top += dy; Bottom += dy; CapTop += dy; FirstBase += dy; LastBase += dy;
        }
    }

    /// <summary>Lettering helpers of the Panels group: what counts as lettering, its cap height and baselines,
    /// and splitting it into one artistic text object per line.</summary>
    internal static class PanelsText
    {
        /// <summary>Plain artistic or paragraph text (not text on a path).</summary>
        public static bool IsText(Shape s)
        {
            try
            {
                if (s.Type != cdrShapeType.cdrTextShape) return false;
                var t = s.Text.Type;
                return t == cdrTextType.cdrArtisticText || t == cdrTextType.cdrParagraphText;
            }
            catch { return false; }
        }

        /// <summary>
        /// Measures an object. For lettering this makes a temporary copy that reads "H", turns it into
        /// curves to find the cap height, and deletes it, so call it inside <see cref="ToolKit.Run"/>.
        /// </summary>
        public static PanelsItem Measure(Shape s)
        {
            var it = new PanelsItem { Shape = s, Left = s.LeftX, Right = s.RightX, Top = s.TopY, Bottom = s.BottomY };
            it.CapTop = it.Top;
            it.FirstBase = it.LastBase = it.Bottom;
            if (!IsText(s)) return it;
            it.IsText = true;

            double capH = -1, hBase = double.NaN;
            Shape h = null;
            try
            {
                h = s.Duplicate();
                h.Text.Story.Text = "H";
                h.ConvertToCurves();
                capH = h.TopY - h.BottomY;
                hBase = h.BottomY;
            }
            catch (Exception ex) { Log.Write("tools: panels: cap height not measured: " + ex.Message); }
            finally { try { h?.Delete(); } catch { } }

            var story = s.Text.Story;
            int lines = 1;
            try { lines = Math.Max(1, story.Lines.Count); } catch { }
            bool para = s.Text.Type == cdrTextType.cdrParagraphText;
            double? apiFirst = Baseline(story, 1, it);
            // artistic text keeps its first baseline when its words change, so the "H" copy shows it exactly;
            // paragraph text can move inside its frame, so there the line's own baseline comes first
            double first = para ? (apiFirst ?? Or(hBase, it.Bottom)) : Or(hBase, apiFirst ?? it.Bottom);
            double last = lines > 1 ? (Baseline(story, lines, it) ?? it.Bottom) : first;
            if (!(capH > 0)) capH = Math.Max(0, it.Top - first);
            it.FirstBase = first;
            it.LastBase = Math.Min(first, last);
            it.CapTop = first + capH;
            return it;
        }

        private static double Or(double v, double fallback) => double.IsNaN(v) ? fallback : v;

        // the baseline of line n (1-based) from CorelDRAW, or null when it is not there or not believable
        private static double? Baseline(TextRange story, int n, PanelsItem it)
        {
            try
            {
                TextRange line = story.Lines[n];
                var box = line.Baselines.BoundingBox;
                double y = box.Bottom;
                double slack = 0.02 + (it.Top - it.Bottom) * 0.02;
                if (y < it.Bottom - slack || y > it.Top + slack) return null;
                return y;
            }
            catch { return null; }
        }

        /// <summary>True when the text is paragraph text or has more than one line.</summary>
        public static bool NeedsSplit(Shape s)
        {
            if (!IsText(s)) return false;
            try { return s.Text.Type == cdrTextType.cdrParagraphText || s.Text.Story.Lines.Count > 1; }
            catch { return false; }
        }

        /// <summary>
        /// Splits paragraph or multi-line text into one artistic text object per line, each where its line was,
        /// with the same font, size and alignment (CorelDRAW's own Convert to artistic text and Break apart, which
        /// keep every line in place). Blank lines are dropped. Returns the lines (the shape itself when it is
        /// already one line of artistic text). Call inside <see cref="ToolKit.Run"/>.
        /// </summary>
        public static List<Shape> SplitLines(Shape s)
        {
            var result = new List<Shape>();
            if (!NeedsSplit(s)) { result.Add(s); return result; }

            if (s.Text.Type == cdrTextType.cdrParagraphText)
            {
                HardBreaks(s.Text.Story);
                s.CreateSelection();
                s.Text.ConvertToArtistic();
                s = Alive(s) ? s : ToolKit.App.ActiveShape;
            }
            int lines = 1;
            try { lines = s.Text.Story.Lines.Count; } catch { }
            if (lines <= 1) { result.Add(s); return result; }

            foreach (Shape part in s.BreakApartEx())
            {
                string text = null;
                try { text = part.Text.Story.Text; } catch { }
                if (text != null && text.Trim().Length == 0) { part.Delete(); continue; }
                result.Add(part);
            }
            return result;
        }

        // ends every wrapped line of paragraph text with a line break, so the converted artistic text keeps
        // the lines exactly as they were shown (the break goes where the frame wrapped the line anyway; the
        // space it wrapped at becomes the break, so centred and right-aligned lines do not shift)
        private static void HardBreaks(TextRange story)
        {
            int n = story.Lines.Count;
            for (int i = n; i >= 2; i--)
            {
                TextRange before = story.Lines[i - 1];
                var t = before.Text ?? "";
                if (t.EndsWith("\r") || t.EndsWith("\n") || t.EndsWith("\v")) continue;
                if (t.EndsWith(" ")) { TextRange space = before.Characters.Last; space.Text = "\r"; }
                else { TextRange line = story.Lines[i]; line.InsertBefore("\r"); }
            }
        }

        private static bool Alive(Shape s)
        {
            try { return s.Type == cdrShapeType.cdrTextShape; } catch { return false; }
        }
    }
}
