using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Place from library (Library): a design from the shop library comes onto the drawing layer of the page in front,
    /// centered, all of it selected, as one undo step. Every top shape gets the library tag (<see cref="LibraryPlacedTag"/>)
    /// and the stone parts come in gray with the granite pending (owner, 2026-12-09: a template comes in gray until a
    /// granite is picked), so a granite click puts the granite on. Open to everyone. A file picker for now; the Library tab
    /// takes its place in round 3.
    /// </summary>
    internal static class LibraryPlace
    {
        internal const string Title = "Place from library";

        internal static void Run(ToolArgs a)
        {
            var root = LibraryStore.Root;
            LibraryStore.MustReach(root);
            try { LibraryStore.EnsureStarting(root); } catch (Exception ex) { Log.Write("library: starting folders not made: " + ex.Message); }
            var path = Pick(root);
            if (string.IsNullOrWhiteSpace(path)) return;
            if (!File.Exists(path)) throw new ToolStop("This file is not there any more: " + path);
            if (!string.Equals(Path.GetExtension(path), ".cdr", StringComparison.OrdinalIgnoreCase)) throw new ToolStop("Choose a .cdr design from the shop library.");
            var item = Details(root, path);
            var note = Place(path, item);
            ToolDialogs.Info(Title, note);
        }

        /// <summary>
        /// Places one library .cdr (as <see cref="Run"/> does, without asking) and returns the note. Used by the Library tab
        /// in round 3.
        /// </summary>
        internal static string Place(string path, LibraryItem item)
        {
            bool fresh = MonuCadDraw.NewDocumentIfNone();
            var app = ToolKit.App;
            var target = ToolKit.Doc;
            Document src = null;
            bool opened = false;
            int count = 0;
            try
            {
                src = OpenSource(app, path, out opened);
                try { target.Activate(); } catch { }
                var place = LibraryPlacedTag.NewPlace();
                var tag = new LibraryPlacedTag { Kind = item.Kind, Number = item.Number, Version = item.Version, Place = place }.ToJson();
                Pieces.RunQuiet(Title + ": " + MonuCadDraw.Cut(item.Number, 60), d => count = Copy(d, src, tag, fresh));
            }
            finally
            {
                if (src != null && opened) { try { src.Dirty = false; src.Close(); } catch (Exception ex) { Log.Write("library: design file not closed: " + ex.Message); } }
                try { target.Activate(); } catch { }
                ToolKit.Redraw();
            }
            if (count == 0) throw new ToolStop("This design has nothing in it to place: " + path);
            Log.Write("library: placed " + item.Kind + " " + item.Number + " v" + item.Version + ", " + count + " shapes");
            var name = string.IsNullOrWhiteSpace(item.Name) ? "" : " " + item.Name.Trim();
            return "Placed " + item.Number + name + ". The granite is gray until you pick one.";
        }

        // the design's .cdr opened (or the one already open); opened is false when it was already open, so it stays open
        private static Document OpenSource(Application app, string path, out bool opened)
        {
            opened = false;
            try
            {
                foreach (Document d in app.Documents)
                {
                    string full = null;
                    try { full = d.FullFileName; } catch { }
                    if (!string.IsNullOrEmpty(full) && string.Equals(full, path, StringComparison.OrdinalIgnoreCase)) return d;
                }
            }
            catch { }
            Document doc;
            try { doc = app.OpenDocument(path, 0); }
            catch (Exception ex) { throw new ToolStop("CorelDRAW could not open this design (" + ex.Message + "): " + path); }
            if (doc == null) throw new ToolStop("CorelDRAW could not open this design: " + path);
            opened = true;
            return doc;
        }

        // inside the one undo step: the design's shapes copied onto the drawing layer, centered, tagged, gray, selected
        private static int Copy(Document d, Document src, string tag, bool fresh)
        {
            Page from = null;
            try { from = src.Pages[1]; } catch { }
            if (from == null) return 0;
            var shapes = FillsGranite.PageShapes(from);
            if (shapes.Count == 0) return 0;
            var layer = MonuCadDraw.DrawingLayer(d);
            var made = LinesGeometry.Range(shapes).CopyToLayer(layer);
            var tops = FillsActions.List(made);
            if (tops.Count == 0) return 0;
            made.GetBoundingBox(out double x, out double y, out double w, out double h, false);
            var page = d.ActivePage;
            if (fresh) MonuCadDraw.FitPage(page, w, h);
            made.Move(page.CenterX - (x + w / 2), page.CenterY - (y + h / 2));
            foreach (var s in tops) { try { ToolKit.SetTag(s, LibraryPlacedTag.TagName, tag); } catch { } }
            // again on placing, so a .cdr put in the library folder by hand also comes in gray (owner, 2026-12-09)
            FillsGranite.MakePending(tops);
            try { d.ClearSelection(); made.CreateSelection(); } catch { }
            return tops.Count;
        }

        /// <summary>
        /// The design's details: its .json beside it, else made up from where it lies (owner, 2026-12-09: the file name is
        /// the design number for now; Emblems or Monuments from the folder).
        /// </summary>
        internal static LibraryItem Details(string root, string cdrPath)
        {
            var it = LibraryStore.Read(Path.ChangeExtension(cdrPath, ".json"));
            var folderDir = Path.GetDirectoryName(cdrPath) ?? "";
            var kindDir = Path.GetDirectoryName(folderDir) ?? "";
            if (it == null)
            {
                bool emblem = string.Equals(Path.GetFileName(kindDir), LibraryItem.KindFolder(LibraryItem.Emblem), StringComparison.OrdinalIgnoreCase);
                it = new LibraryItem { Kind = emblem ? LibraryItem.Emblem : LibraryItem.Monument, Folder = Path.GetFileName(folderDir) };
            }
            it.Number = Path.GetFileNameWithoutExtension(cdrPath);
            return it;
        }

        private static string Pick(string root)
        {
            if (ToolDialogs.Scripted != null) return ToolDialogs.Scripted("open", Title, root) as string;
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = Title, CheckFileExists = true, Multiselect = false,
                Filter = "Shop library design (*.cdr)|*.cdr"
            };
            if (Directory.Exists(root)) dlg.InitialDirectory = root;
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }
    }
}
