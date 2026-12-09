using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Layer tools for the active page: each object on its own layer, merge all layers into one, delete
    /// empty layers. Master, guide, grid and desktop layers are never touched; the stacking order is kept.
    /// </summary>
    internal static class ArrangeLayers
    {
        /// <summary>Each selected object on a new layer of its own.</summary>
        internal static void ToLayers()
        {
            var sel = ToolKit.Selection(1, "Select the objects to put on their own layers first.");
            int moved = 0, skipped = 0;
            ToolKit.Run("Each object on its own layer", d =>
            {
                var page = d.ActivePage;
                foreach (var l in ArrangeShapes.LayersBottomUp(page))
                {
                    Layer below = l;                             // each new layer goes above the one before it
                    foreach (var s in ArrangeShapes.BackToFront(l))
                    {
                        if (!sel.Exists(s)) continue;
                        var layer = page.CreateLayer(ArrangeShapes.FreeLayerName(page, LayerName(s, moved + 1)));
                        layer.MoveAbove(below);
                        s.MoveToLayer(layer);
                        below = layer;
                        moved++;
                    }
                }
                skipped = sel.Count - moved;                     // objects on master layers (they belong to every page) or inside a group
            });
            if (skipped > 0)
                ToolDialogs.Info("Each object on its own layer", "Moved " + moved + " objects. " + skipped
                    + " were left where they are: they are on a master layer or inside a group.");
            Log.Write("tools: " + moved + " objects put on their own layers");
        }

        private static string LayerName(Shape s, int n)
        {
            string name = null;
            try { name = s.Name; } catch { }
            return string.IsNullOrWhiteSpace(name) ? "Object " + n : name.Trim();
        }

        /// <summary>Moves everything on the active page onto its bottom layer, renamed "Layer 1", and deletes the emptied layers.</summary>
        internal static void Merge()
        {
            var doc = ToolKit.Doc;
            var layers = ArrangeShapes.LayersBottomUp(doc.ActivePage);
            if (layers.Count < 2) throw new ToolStop("This page has only one layer already.");
            int hidden = layers.Count(l => !Is(() => l.Visible) || !Is(() => l.Editable));
            if (hidden > 0 && !ToolDialogs.Confirm("Merge all layers into one",
                    hidden + (hidden == 1 ? " layer is" : " layers are") + " hidden or locked. Merging makes everything on them visible and editable on Layer 1. Merge anyway?",
                    "Merge"))
                return;
            ToolKit.Run("Merge all layers", d =>
            {
                var target = layers[0];
                Open(target);
                foreach (var l in layers.Skip(1))
                {
                    Open(l);
                    foreach (var s in ArrangeShapes.BackToFront(l)) MoveTo(s, target);   // each lands on top: order kept
                    l.Delete();
                }
                target.Name = "Layer 1";
                target.Activate();
            });
            Log.Write("tools: merged " + layers.Count + " layers");
        }

        private static bool Is(System.Func<bool> read)
        {
            try { return read(); } catch { return true; }
        }

        private static void Open(Layer l)
        {
            try { if (!l.Visible) l.Visible = true; } catch { }
            try { if (!l.Editable) l.Editable = true; } catch { }
        }

        private static void MoveTo(Shape s, Layer target)
        {
            bool locked = false;
            try { locked = s.Locked; if (locked) s.Locked = false; } catch { }
            s.MoveToLayer(target);
            if (locked) s.Locked = true;
        }

        /// <summary>Deletes the active page's empty artwork layers (always keeping one).</summary>
        internal static void DeleteEmpty()
        {
            var doc = ToolKit.Doc;
            var layers = ArrangeShapes.LayersBottomUp(doc.ActivePage);
            var empty = layers.Where(l => l.Shapes.Count == 0).ToList();
            if (empty.Count == layers.Count && empty.Count > 0) empty.RemoveAt(0);   // a page keeps one layer
            if (empty.Count == 0) throw new ToolStop("There are no empty layers on this page.");
            ToolKit.Run("Delete empty layers", d =>
            {
                foreach (var l in empty) l.Delete();
            });
            Log.Write("tools: deleted " + empty.Count + " empty layers");
            ToolDialogs.Info("Delete empty layers", "Deleted " + empty.Count + (empty.Count == 1 ? " empty layer." : " empty layers."));
        }
    }
}
