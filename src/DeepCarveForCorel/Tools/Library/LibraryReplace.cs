using System;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Replace emblem (Library): the selected emblem is swapped for one from the shop library. The new emblem goes at the
    /// same middle and the same height as the old one, in one undo step, and the old one is deleted (Ctrl+Z puts it back)
    /// (owner, 2026-12-09). The emblem is found by <see cref="LibraryEmblems.IsEmblem"/>; when nothing selected is an
    /// emblem but exactly one group is selected, the user is asked first. Open to everyone: it changes the drawing, not the
    /// shop library.
    /// </summary>
    internal static class LibraryReplace
    {
        internal const string Title = "Replace emblem";
        internal const string NeedEmblem = "Select the emblem to replace first.";

        internal static void Run(ToolArgs a)
        {
            var old = Selected();
            if (old == null) return;
            var root = LibraryStore.Root;
            LibraryStore.MustReach(root);
            try { LibraryStore.EnsureStarting(root); } catch (Exception ex) { Log.Write("library: starting folders not made: " + ex.Message); }
            string path;
            if (LibraryTools.FromPage(a)) path = LibraryTools.Text(a, "path");   // the emblem picked on the Library tab (round 3)
            else
            {
                var start = LibraryStore.KindDir(root, LibraryItem.Emblem);
                path = LibraryPlace.Pick(System.IO.Directory.Exists(start) ? start : root, Title);
            }
            if (string.IsNullOrWhiteSpace(path)) return;
            var item = LibraryPlace.Checked(root, path);
            LibraryTools.Done(a, Title, Replace(old, path, item));
        }

        /// <summary>
        /// The selected emblem: the one selected top shape <see cref="LibraryEmblems.IsEmblem"/> knows, or (after a
        /// question) the only selected group. Null when the user said no.
        /// </summary>
        internal static Shape Selected()
        {
            var sel = ToolKit.Selection(1, NeedEmblem);
            var tops = FillsActions.List(sel);
            var emblems = tops.Where(s => { try { return LibraryEmblems.IsEmblem(s); } catch { return false; } }).ToList();
            if (emblems.Count > 1) throw new ToolStop("Select only one emblem to replace.");
            if (emblems.Count == 1) return emblems[0];
            if (tops.Count == 1 && ToolKit.IsGroup(tops[0]))
                return ToolDialogs.Confirm(Title, "The selected group is not marked as an emblem. Replace it with an emblem from the shop library anyway?", "Replace", "Cancel")
                    ? tops[0] : null;
            throw new ToolStop("The selection is not an emblem. " + NeedEmblem);
        }

        /// <summary>Replaces <paramref name="old"/> with the library emblem at <paramref name="path"/> and returns the note (the Library tab, round 3).</summary>
        internal static string Replace(Shape old, string path, LibraryItem item)
        {
            if (old == null) throw new ToolStop(NeedEmblem);
            if (item.Kind != LibraryItem.Emblem)
                throw new ToolStop("This design is a monument template, not an emblem. Choose one from the Emblems folder of the shop library.");
            var box = ToolKit.Look(d =>
            {
                old.GetBoundingBox(out double x, out double y, out double w, out double h);
                return new TemplateScale.Box(x, y, w, h);
            });
            if (box.H <= 1e-6) throw new ToolStop("The selected emblem has no height.");
            // the new emblem joins the placing the old one belonged to, so it stays part of the placed template and Resize
            // template moves it with the stone (review fix; owner, 2026-12-09)
            var keepPlace = ToolKit.Look(d => LibraryPlacedTag.FromJson(ToolKit.GetTag(old, LibraryPlacedTag.TagName))?.Place);
            LibraryPlace.Bring(path, item, Title + ": " + MonuCadDraw.Cut(item.Number, 60), false, box.H, (box.CX, box.CY), d =>
            {
                try { if (old.Locked) old.Locked = false; } catch { }
                old.Delete();
            }, keepPlace);
            Log.Write("library: replaced an emblem with " + item.Number + " v" + item.Version + ", " + LibraryResize.Inches(box.H) + " tall");
            var name = string.IsNullOrWhiteSpace(item.Name) ? "" : " " + item.Name.Trim();
            return "Replaced the emblem with " + item.Number + name + ", " + LibraryResize.Inches(box.H) + " tall, in the same spot. Ctrl+Z puts the old one back.";
        }
    }
}
