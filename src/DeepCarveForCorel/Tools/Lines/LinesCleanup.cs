using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using static DeepCarve.Corel.Tools.LinesGeometry;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Lines "Clean up" tools that change a lot at once, so they show what they will do and ask first:
    /// deleting small pieces and repairing a DXF import.
    /// </summary>
    internal static class LinesCleanup
    {
        private const double JoinSmall = 0.01, JoinMedium = 0.1, JoinLarge = 1.0;

        // ------------------------------------------------------------------ Delete small pieces

        /// <summary>
        /// Finds the pieces smaller than the preset in both width and height (in the selection, or on the
        /// page after asking), selects them so they can be seen, and deletes them only when the person says so.
        /// Text is never deleted; pieces that look like dots get a warning (they may be i-dots or periods).
        /// </summary>
        internal static void SmallPieces(ToolArgs a)
        {
            const string title = "Delete small pieces";
            if (!LinesTools.Preset(a, "lines.small", title, "Find pieces smaller than this in both width and height:")) return;
            var size = ToolSettings.Number("lines.small");

            var sel = ToolKit.Selection(0);
            bool page = sel == null || sel.Count == 0;
            if (page && !ToolDialogs.Confirm(title, "Nothing is selected. Look for pieces smaller than " + LinesTools.In(size) + " on the whole page?", "Look on the page"))
                return;

            int text = 0, dots = 0;
            var small = ToolKit.Look(d =>
            {
                var found = new List<Shape>();
                foreach (var s in page ? PageLeaves(d.ActivePage) : Leaves(sel))
                {
                    LinesBox b;
                    try { if (s.Locked) continue; b = BoxOf(s); } catch { continue; }
                    if (b.W >= size || b.H >= size) continue;
                    if (ToolKit.IsText(s)) { text++; continue; }
                    found.Add(s);
                    if (b.H > 0 && b.W / b.H > 0.6 && b.W / b.H < 1.6) dots++;
                }
                return found;
            });

            var where = page ? "on this page" : "in the selection";
            if (small.Count == 0)
            {
                ToolDialogs.Info(title, "No pieces smaller than " + LinesTools.In(size) + " " + where + "." + TextNote(text));
                return;
            }

            // so they can be seen before anything goes (across layers this can fail; the question still comes)
            try { Range(small).CreateSelection(); } catch (System.Exception ex) { Log.Write("tools: lines.small select failed: " + ex.Message); }
            ToolKit.Redraw();
            var msg = "Delete " + small.Count + (small.Count == 1 ? " piece" : " pieces") + " smaller than " + LinesTools.In(size) + "? " + (small.Count == 1 ? "It is" : "They are") + " selected now.";
            if (dots > 0)
                msg += "\n\n" + dots + (dots == 1 ? " of them looks" : " of them look") + " like a dot: check it is not the dot of an i or a period in lettering that was turned into curves.";
            msg += TextNote(text);
            if (!ToolDialogs.Confirm(title, msg, "Delete"))
            {
                Log.Write("tools: lines.small kept " + small.Count);
                return;    // they stay selected, to look at or delete by hand
            }

            ToolKit.Run(title, d => { foreach (var s in small) s.Delete(); });
            Log.Write("tools: lines.small deleted " + small.Count + " under " + LinesTools.In(size) + (page ? " (page)" : ""));
        }

        private static string TextNote(int text) =>
            text == 0 ? "" : "\n\n" + text + (text == 1 ? " small text object was" : " small text objects were") + " left alone (text is never deleted).";

        // ------------------------------------------------------------------ Repair a DXF import

        /// <summary>
        /// Repairs a DXF import on the current page: merges its layers into one, combines the lines and
        /// joins their ends into closed shapes (gaps up to 0.01, then 0.1, then 1 in), then applies the shop
        /// grayscale. Works on one page; a multi-page file is repaired page by page.
        /// </summary>
        internal static void RepairDxf(ToolArgs a)
        {
            const string title = "Repair a DXF import";
            var doc = ToolKit.Doc;
            int pages = doc.Pages.Count;
            if (ToolKit.Look(d => PageLeaves(d.ActivePage).Count) == 0)
                throw new ToolStop("There is nothing to repair on this page (or its layers are locked or hidden).");
            var msg = "Repair the drawing on this page? Its layers are merged into one, the lines are joined into closed shapes and the shop grayscale is applied. Ctrl+Z undoes it in one step.";
            if (pages > 1) msg += "\n\nThis file has " + pages + " pages: only this page is repaired. Go to each other page and run it again.";
            if (!ToolDialogs.Confirm(title, msg, "Repair")) return;

            int merged = 0, skipped = 0, before = 0;
            GrayResult res = null;
            ToolKit.Run(title, d =>
            {
                var page = d.ActivePage;
                var target = MergeLayers(page, out merged, out skipped);
                target.Shapes.All().UngroupAll();
                var shapes = new List<Shape>();
                foreach (Shape s in target.Shapes) shapes.Add(s);
                before = shapes.Count;
                res = Grayscale(shapes, new[] { JoinSmall, JoinMedium, JoinLarge }, sharedEdges: true);
            });
            Log.Write("tools: lines.dxf " + before + " objects, layers merged " + merged + ", skipped " + skipped + ", pieces " + res.Pieces + ", counters " + res.Counters + ", open " + res.Open);

            var note = "Done: " + (res.Pieces + res.Counters) + " closed shapes" + (merged > 0 ? ", " + merged + (merged == 1 ? " layer" : " layers") + " merged" : "") + ".";
            if (skipped > 0) note += "\n\n" + skipped + (skipped == 1 ? " locked or hidden layer was" : " locked or hidden layers were") + " left as they were.";
            var gray = LinesTools.GrayNote(res);
            if (gray.Length > 0) note += "\n\n" + gray;
            ToolDialogs.Info(title, note);
        }

        // moves every shape of the page's usable layers onto one (the active layer when usable) and removes the emptied layers
        private static Layer MergeLayers(Page page, out int merged, out int skipped)
        {
            merged = 0;
            var usable = UsableLayers(page);
            skipped = 0;
            foreach (Layer l in page.Layers)
            {
                try { if (!l.IsSpecialLayer && !l.Master && (!l.Visible || !l.Editable) && l.Shapes.Count > 0) skipped++; } catch { }
            }
            if (usable.Count == 0) return null;

            Layer target = null;
            try { var active = page.ActiveLayer; target = usable.FirstOrDefault(l => l.Index == active.Index && l.Name == active.Name); } catch { }
            target = target ?? usable[0];
            foreach (var l in usable)
            {
                if (l.Index == target.Index && l.Name == target.Name) continue;
                var shapes = l.Shapes.All();
                if (shapes.Count > 0) shapes.MoveToLayer(target);
                if (l.Shapes.Count == 0) { l.Delete(); merged++; }
            }
            return target;
        }
    }
}
