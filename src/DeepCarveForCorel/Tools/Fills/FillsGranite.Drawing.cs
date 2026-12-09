using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    // FillsGranite, part: the whole drawing: counts, the document mark, one undo step with locked shapes unlocked.
    internal static partial class FillsGranite
    {
        // ------------------------------------------------------------------ the whole drawing

        /// <summary>How the drawing's granite stands: shapes showing granite, and shapes grayed that could come back.</summary>
        public static void Count(Document d, out int showing, out int grayed)
        {
            showing = 0; grayed = 0;
            foreach (var s in Parts(DocShapes(d)))
            {
                var tag = ReadTag(s);
                if (!IsGranite(tag))
                {
                    // painted lettering with no granite, grayed: its paint comes back with "Bring the granite back"
                    if (KeepsPaint(s, tag)) grayed++;
                    continue;
                }
                if (NeedsRestore(s, tag)) grayed++;
                else if (tag.FinishValue is GraniteFinish f && !FillsFinish.IsPlain(f) && IsPattern(s)) showing++;
            }
        }

        /// <summary>
        /// True while any shape in the drawing carries a granite tag (finish-only tags don't count, except grayed painted
        /// lettering whose paint comes back with the granite).
        /// </summary>
        public static bool AnyTagged(Document d)
        {
            foreach (var s in Parts(DocShapes(d, true)))
            {
                var t = ReadTag(s);
                if (IsGranite(t) || KeepsPaint(s, t)) return true;
            }
            return false;
        }

        // a finish-only tag of grayed painted lettering (Lettering or White, a remembered paint, the shape black or white now)
        private static bool KeepsPaint(Shape s, GraniteTag t)
        {
            try { return t != null && t.Paint != null && t.FinishValue is GraniteFinish f && FillsFinish.IsPlain(f) && NeedsRestore(s, t); }
            catch { return false; }
        }

        /// <summary>A tag that names a granite (not only a finish, or an old drawing's stain colour).</summary>
        public static bool IsGranite(GraniteTag t) => t != null && (t.Key != null || t.Name != null);

        /// <summary>Keeps the document's "DeepCarveGranite" mark in step: "Yes" while anything is tagged, removed when nothing is.</summary>
        public static void MarkDoc(Document d)
        {
            try { ToolKit.SetDocTag(d, TagName, AnyTagged(d) ? "Yes" : null); }
            catch (Exception ex) { Log.Write("tools: granite mark not kept: " + ex.Message); }
        }

        /// <summary>
        /// Runs <paramref name="work"/> on a whole document as one undo step in inches, with locked shapes and
        /// locked layers unlocked while it runs and locked again after (never left unlocked).
        /// Works on THIS document, never on the active one.
        /// </summary>
        public static T OnDocument<T>(Document d, string undoName, Func<List<Shape>, T> work)
        {
            var app = ToolKit.App;
            var unit = d.Unit;
            bool grouped = false, optimized = false;
            var lockedLayers = new List<Layer>();
            var lockedShapes = new List<Shape>();
            try
            {
                d.BeginCommandGroup(undoName);
                grouped = true;
                d.Unit = cdrUnit.cdrInch;
                if (app != null) { app.Optimization = true; app.EventsEnabled = false; optimized = true; }
                foreach (var l in AllLayers(d))
                {
                    try { if (!l.Editable) { l.Editable = true; lockedLayers.Add(l); } } catch { }
                }
                var top = DocShapes(d);
                lockedShapes = UnlockAll(top);
                return work(Parts(top));
            }
            finally
            {
                Relock(lockedShapes);
                foreach (var l in lockedLayers) { try { l.Editable = false; } catch { } }
                try { d.Unit = unit; } catch { }
                if (optimized) { try { app.EventsEnabled = true; app.Optimization = false; } catch { } }
                if (grouped) { try { d.EndCommandGroup(); } catch { } }
                ToolKit.Redraw();
            }
        }

        private static IEnumerable<Layer> AllLayers(Document d)
        {
            var list = new List<Layer>();
            foreach (Page p in d.Pages) foreach (Layer l in p.Layers) if (Usable(l)) list.Add(l);
            try { foreach (Layer l in d.MasterPage.Layers) if (Usable(l)) list.Add(l); } catch { }
            return list;
        }

        /// <summary>Unlocks these shapes and anything locked inside them; returns what to lock again with <see cref="Relock"/>.</summary>
        public static List<Shape> UnlockAll(IEnumerable<Shape> top)
        {
            var list = new List<Shape>();
            foreach (var s in top) Unlock(s, list, 0);
            return list;
        }

        public static void Relock(List<Shape> shapes)
        {
            foreach (var s in shapes) { try { s.Locked = true; } catch { } }
        }

        private static void Unlock(Shape s, List<Shape> unlocked, int depth)
        {
            if (depth > 30) return;
            try { if (s.Locked) { s.Locked = false; unlocked.Add(s); } } catch { }
            try
            {
                if (s.Type == cdrShapeType.cdrGroupShape) foreach (Shape c in s.Shapes) Unlock(c, unlocked, depth + 1);
                var pc = s.PowerClip;
                if (pc != null) foreach (Shape c in pc.Shapes) Unlock(c, unlocked, depth + 1);
            }
            catch { }
        }
    }
}
