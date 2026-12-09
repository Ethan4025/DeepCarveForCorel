using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    // FillsGranite, part: finding the shapes granite goes on, and the finish a shape gets.
    internal static partial class FillsGranite
    {
        // ------------------------------------------------------------------ finding shapes

        /// <summary>Every fillable part of these shapes: into groups and PowerClips, never into effect groups (bevels, shadows...).</summary>
        public static List<Shape> Parts(IEnumerable<Shape> top)
        {
            var list = new List<Shape>();
            foreach (var s in top) Collect(s, list, 0);
            return list;
        }

        private static void Collect(Shape s, List<Shape> list, int depth)
        {
            if (depth > 30) return;
            cdrShapeType t;
            try { t = s.Type; } catch { return; }
            switch (t)
            {
                case cdrShapeType.cdrDropShadowGroupShape:
                case cdrShapeType.cdrBevelGroupShape:
                case cdrShapeType.cdrContourGroupShape:
                case cdrShapeType.cdrExtrudeGroupShape:
                case cdrShapeType.cdrBlendGroupShape:
                case cdrShapeType.cdrCustomEffectGroupShape:
                case cdrShapeType.cdrArtisticMediaGroupShape:
                case cdrShapeType.cdrGuidelineShape:
                    return;
                case cdrShapeType.cdrGroupShape:
                    foreach (Shape c in s.Shapes) Collect(c, list, depth + 1);
                    return;
            }
            list.Add(s);
            PowerClip pc = null;
            try { pc = s.PowerClip; } catch { }
            if (pc != null) foreach (Shape c in pc.Shapes) Collect(c, list, depth + 1);
        }

        /// <summary>The top-level shapes of every layer of a page that granite may go on (not "Notes", not guides or grid).</summary>
        public static List<Shape> PageShapes(Page page, bool masterToo = false)
        {
            var list = new List<Shape>();
            foreach (Layer l in page.Layers)
            {
                if (!Usable(l) || (!masterToo && IsMaster(l))) continue;
                foreach (Shape s in l.Shapes) list.Add(s);
            }
            return list;
        }

        /// <summary>The top-level shapes of every page (and the master page) of a document, except pages made by the black-and-white copy.</summary>
        public static List<Shape> DocShapes(Document d, bool copiesToo = false)
        {
            var list = new List<Shape>();
            foreach (Page p in d.Pages)
            {
                if (!copiesToo && IsCopyPage(p)) continue;
                list.AddRange(PageShapes(p));
            }
            try { list.AddRange(PageShapes(d.MasterPage, true)); } catch { }
            return list;
        }

        public static bool IsCopyPage(Page p)
        {
            try { return (p.Name ?? "").StartsWith(CopyPageName, StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }

        private static bool Usable(Layer l)
        {
            try { return !l.IsSpecialLayer && !string.Equals((l.Name ?? "").Trim(), "Notes", StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }

        private static bool IsMaster(Layer l) { try { return l.Master; } catch { return false; } }

        /// <summary>False for a shape on a "Notes" layer (or whose layer can't be read).</summary>
        public static bool OnUsableLayer(Shape s)
        {
            try { return Usable(s.Layer); } catch { return true; }
        }

        /// <summary>
        /// The finish a shape gets: from our tag, else its gray, else the granite picture it shows.
        /// A tagged shape the user has since given another shop gray takes the finish of that gray (the
        /// user changed the finish), unless the gray is simply an old drawing's plain-gray stain colour (stain
        /// "Gray" was K50 on lettering). Null when the shape is not a granite shape (colour artwork, another gray,
        /// a black or white shape with transparency).
        /// </summary>
        public static GraniteFinish? FinishOf(Shape s, GraniteTag tag)
        {
            var tagged = tag?.FinishValue;
            int k = ShapeK(s);
            var gray = FillsFinish.FromK(k);
            GraniteFinish? f;
            if (tagged == null) f = gray ?? (k < 0 && IsPattern(s) && Shows(s, out _, out var shown) ? shown : (GraniteFinish?)null);
            else if (gray != null && gray != tagged && !ShowsOldStainGray(s, tag)) f = gray;
            // a granite shape that shows neither a finish gray nor a picture now (painted, colored or re-grayed by hand
            // since, or after Ctrl+Z): the fill wins over the tag, it keeps its color
            else if (gray == null && !FillsFinish.IsPlain(tagged.Value) && !IsPattern(s)) return null;
            else f = tagged;
            if (f != null && FillsFinish.IsPlain(f.Value) && HasTransparency(s)) return null;
            return f;
        }

        // old drawings: a lettering or white shape stained with a plain-gray stain colour (Gray K50, Dark Gray K80...) showing
        // exactly that gray. Old stains were always plain K grays: a blue finish shade (the Starburst shade reads as key 50,
        // as the old "Gray" stain did) never counts as one.
        private static bool ShowsOldStainGray(Shape s, GraniteTag tag)
        {
            if (!(tag.FinishValue is GraniteFinish f) || !FillsFinish.IsPlain(f)) return false;
            return FillsOldStains.PlainK(tag.Stain) is int pk && PlainShapeK(s) == pk;
        }

        /// <summary>
        /// As <see cref="ShapeK"/>, but only when the shape (for a text with letters of several fills: letters in that key)
        /// shows a PLAIN K gray; -1 for a blue finish shade. For old drawings' plain-gray stains.
        /// </summary>
        public static int PlainShapeK(Shape s)
        {
            int k = ShapeK(s);
            if (k < 0) return -1;
            var runs = MixedRuns(s);
            if (runs == null) { try { return ToolKit.PlainGrayK(s.Fill) == k ? k : -1; } catch { return -1; } }
            foreach (var r in runs) { try { if (ToolKit.PlainGrayK(r.Fill) == k) return k; } catch { } }
            return -1;
        }

        /// <summary>True when the shape shows a picture fill (a text with letters of several fills: when any of its letters do).</summary>
        public static bool IsPattern(Shape s)
        {
            var runs = MixedRuns(s);
            if (runs != null)
            {
                foreach (var r in runs) { try { if (r.Fill.Type == cdrFillType.cdrPatternFill) return true; } catch { } }
                return false;
            }
            try { return s.Fill.Type == cdrFillType.cdrPatternFill; } catch { return false; }
        }

        private static bool HasTransparency(Shape s)
        {
            try { return s.Transparency.Type != cdrTransparencyType.cdrNoTransparency; } catch { return false; }
        }

        private static bool CanFill(Shape s)
        {
            try { return s.CanHaveFill; } catch { return false; }
        }

        // one shape at a time: a shape CorelDRAW refuses is counted and logged, the others still change
        private static FillsResult Each(IEnumerable<Shape> parts, string what, Action<Shape, FillsResult> one)
        {
            var r = new FillsResult();
            foreach (var s in parts)
            {
                try { one(s, r); }
                catch (Exception ex) { r.Failed++; Log.Write("tools: " + what + " skipped a shape: " + ex.Message); }
            }
            return r;
        }
    }
}
