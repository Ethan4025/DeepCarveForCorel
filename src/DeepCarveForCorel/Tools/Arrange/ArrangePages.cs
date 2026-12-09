using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Page helpers. The Arrange PAGES section (revision page, name page with the date, fit page to artwork, square
    /// page) was removed from the menus 2026-12-06; FitToArtwork stays for the DeepCarve window's page preset,
    /// and new drawings still get page 1 named with the date.
    /// </summary>
    internal static class ArrangePages
    {
        /// <summary>The setting (a flag, so it is not on the Settings panel) that names page 1 of new drawings.</summary>
        internal const string DateNewPagesKey = "macros.date-new-pages";

        /// <summary>Sizes the active page to everything on it and centres the artwork on the page.</summary>
        internal static void FitToArtwork()
        {
            ToolKit.Run("Fit page to the artwork", d =>
            {
                var p = d.ActivePage;
                var layers = ArrangeShapes.LayersBottomUp(p);
                var all = layers.SelectMany(ArrangeShapes.BackToFront).ToList();
                if (all.Count == 0) throw new ToolStop("There is nothing on this page to fit it to.");
                ArrangeShapes.Range(d, all).GetBoundingBox(out var x, out var y, out var w, out var h, false);
                if (w <= 0 || h <= 0) throw new ToolStop("The artwork on this page has no size to fit the page to.");
                p.SetSize(w, h);
                // SetSize keeps the artwork where it was on the page but shifts its coordinates: measure again
                ArrangeShapes.Range(d, all).GetBoundingBox(out x, out y, out w, out h, false);
                var dx = p.CenterX - (x + w / 2);
                var dy = p.CenterY - (y + h / 2);
                foreach (var l in layers) MoveLayer(l, dx, dy);
                Log.Write("tools: page fitted to " + ToolDialogs.Num(w) + " x " + ToolDialogs.Num(h) + " in");
            });
        }

        // moves everything on a layer, locked layers and locked objects included (their locks are put back)
        private static void MoveLayer(Layer l, double dx, double dy)
        {
            if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return;
            bool editable = true;
            try { editable = l.Editable; if (!editable) l.Editable = true; } catch { }
            try
            {
                foreach (var s in ArrangeShapes.BackToFront(l))
                {
                    bool locked = false;
                    try { locked = s.Locked; if (locked) s.Locked = false; } catch { }
                    s.Move(dx, dy);
                    if (locked) s.Locked = true;
                }
            }
            finally { if (!editable) { try { l.Editable = false; } catch { } } }
        }

        private static bool _watching;

        /// <summary>Names the first page of every new drawing from now on (once; ToolCatalog.StartHooks calls it).</summary>
        internal static void Watch()
        {
            if (_watching) return;
            _watching = true;
            DocumentEvents.Created += NameNewDocument;
        }

        /// <summary>
        /// A new drawing was made: its first page is named with today's date, unless the
        /// "macros.date-new-pages" flag is off. Works on the drawing passed in, never the active one.
        /// </summary>
        internal static void NameNewDocument(Document d)
        {
            if (d == null || !ToolSettings.Flag(DateNewPagesKey, true)) return;
            var first = d.Pages.First;
            if (first == null) return;
            first.Name = ArrangeShapes.Today;
            Log.Write("tools: new drawing, page 1 named with the date");
        }
    }
}
