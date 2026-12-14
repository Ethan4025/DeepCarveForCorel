using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The old stone shape builder's live preview layer (navy outlines on a temporary, non-printing layer of their
    /// own). The retired Shapes tab drew it; since 2026-12-14 the Band window's Show on drawing draws its band preview
    /// there (<see cref="LayerOn"/>, <see cref="Mark"/>). A preview left in a drawing is kept
    /// out of every tool and removed before the drawing is saved. Removing it deletes only shapes tagged as preview
    /// (and the layer, once it is empty), never any other shape.
    /// </summary>
    internal static class ShapesPreview
    {
        public const string LayerName = "DeepCarve preview (temporary)";
        private const string PreviewTag = "{\"preview\":true}";

        private static bool _watching;

        /// <summary>Keeps the preview out of saved files (once; ToolCatalog.StartHooks calls it).</summary>
        public static void Watch()
        {
            if (_watching) return;
            _watching = true;
            DocumentEvents.BeforeSave += (doc, file) => { if (Has(doc)) Remove(doc, true); };
        }

        public static bool IsPreviewLayer(Layer layer)
        {
            try { return layer != null && layer.Name == LayerName; } catch { return false; }
        }

        /// <summary>
        /// The preview layer of <paramref name="page"/>, made when missing (the Band window's Show on drawing,
        /// docs\BandBuilder-Plan.md B5 step 6, 2026-12-14): shown, editable, never printed (so never plotted, never in a
        /// proof or the 3D proof, which leave out layers that do not print).
        /// </summary>
        public static Layer LayerOn(Page page)
        {
            var l = Find(page) ?? page.CreateLayer(LayerName);
            try { if (!l.Visible) l.Visible = true; } catch (Exception ex) { Log.Write("tools: preview layer not shown: " + ex.Message); }
            try { if (!l.Editable) l.Editable = true; } catch (Exception ex) { Log.Write("tools: preview layer not unlocked: " + ex.Message); }
            try { if (l.Printable) l.Printable = false; } catch (Exception ex) { Log.Write("tools: preview layer not set to non-printing: " + ex.Message); }
            return l;
        }

        /// <summary>Marks a shape as a preview (removed by <see cref="RemoveFrom"/> and before saving), never plotted and
        /// never a granite piece.</summary>
        public static void Mark(Shape s)
        {
            if (s == null) return;
            ToolKit.SetTag(s, ShapesBuilder.Tag, PreviewTag);
            ToolKit.SetTag(s, ShapesDraw.PlotTag, "omit");
            ToolKit.SetTag(s, Pieces.PieceTag, "0");
        }

        /// <summary>Deletes the preview shapes from every page of this drawing (inside the caller's undo step).
        /// The preview layer on <paramref name="keepLayerOn"/> stays, to be drawn on again.</summary>
        public static void RemoveFrom(Document d, Page keepLayerOn = null)
        {
            foreach (Page page in d.Pages)
            {
                var layer = Find(page);
                if (layer == null) continue;
                try { layer.Editable = true; } catch { }           // our own temporary layer, even if someone locked it
                var gone = new List<Shape>();
                foreach (Shape s in layer.Shapes) if (ShapesBuilder.Read(s)?.Preview == true) gone.Add(s);
                foreach (var s in gone) s.Delete();
                if (layer.Shapes.Count == 0 && (keepLayerOn == null || page.Index != keepLayerOn.Index)) layer.Delete();
            }
        }

        // the given drawing, not the active one: saving a background drawing must clean that drawing
        private static void Remove(Document d, bool saving)
        {
            try
            {
                d.BeginCommandGroup("Remove stone preview");
                try { RemoveFrom(d); }
                finally { d.EndCommandGroup(); }
                Log.Write("tools: shapes preview removed" + (saving ? " before save" : ""));
            }
            catch (Exception ex) { Log.Write("tools: shapes preview not removed: " + ex.Message); }
            finally { ToolKit.Redraw(); }
        }

        private static bool Has(Document d)
        {
            try
            {
                foreach (Page page in d.Pages) if (Find(page) != null) return true;
            }
            catch { }
            return false;
        }

        private static Layer Find(Page page)
        {
            foreach (Layer l in page.Layers) if (IsPreviewLayer(l)) return l;
            return null;
        }
    }
}
