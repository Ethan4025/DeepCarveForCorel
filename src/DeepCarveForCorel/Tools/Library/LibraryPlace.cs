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
    /// granite is picked), so a granite click puts the granite on. An emblem asks for its height first and is scaled evenly
    /// to it (owner, 2026-12-09). Replace emblem uses the same placing (<see cref="Bring"/>). Open to everyone. The drop-down picks a file; the Library tab
    /// gives the design it picked (round 3).
    /// </summary>
    internal static class LibraryPlace
    {
        internal const string Title = "Place from library";

        internal static void Run(ToolArgs a)
        {
            bool page = LibraryTools.FromPage(a);
            // a design from the online library (OnlineLibrary): its details come with it and its file is a temporary
            // copy, so the shop library folder is not needed
            var online = page && a.Values.TryGetValue("item", out var given) ? given as LibraryItem : null;
            string root = null;
            if (online == null)
            {
                root = LibraryStore.Root;
                LibraryStore.MustReach(root);
                try { LibraryStore.EnsureStarting(root); } catch (Exception ex) { Log.Write("library: starting folders not made: " + ex.Message); }
            }
            // the Library tab gives the design it picked (round 3); the drop-down asks with a file picker
            var path = page ? LibraryTools.Text(a, "path") : Pick(root, Title);
            if (string.IsNullOrWhiteSpace(path)) return;
            if (online != null && !File.Exists(path)) throw new ToolStop("The design from the online library could not be opened. Try again.");
            var item = online ?? Checked(root, path);
            double? height = null;
            if (item.Kind == LibraryItem.Emblem)
            {
                // owner, 2026-12-09: placing an emblem asks for its height (the tab asks on the page: 0 keeps the drawn size)
                if (page)
                {
                    var h = LibraryTools.Number(a, "height");
                    if (h != null && (h < 0 || h > 400)) throw new ToolStop("Type a height from 0 to 400 in.");
                    height = h > 0.01 ? h : 0;
                }
                else
                {
                    height = AskHeight(item);
                    if (height == null) return;
                }
            }
            var note = Place(path, item, height);
            LibraryTools.Done(a, Title, note);
        }

        /// <summary>The picked file checked (there, a .cdr) and its details.</summary>
        internal static LibraryItem Checked(string root, string path)
        {
            if (!File.Exists(path)) throw new ToolStop("This file is not there any more: " + path);
            if (!string.Equals(Path.GetExtension(path), ".cdr", StringComparison.OrdinalIgnoreCase)) throw new ToolStop("Choose a .cdr design from the shop library.");
            return Details(root, path);
        }

        /// <summary>
        /// The height to place an emblem at (inches): the saved height first. 0 keeps the size it was drawn. Null when
        /// cancelled.
        /// </summary>
        internal static double? AskHeight(LibraryItem item)
        {
            double saved = item.Height > 0.01 ? Math.Round(item.Height, 3) : 0;
            var v = ToolDialogs.AskNumber(Title, "How tall should emblem " + item.Number + " be?" +
                (saved > 0 ? " It was saved " + LibraryResize.Inches(saved) + " tall." : " Leave 0 to keep the size it was drawn."), saved, "in", 0, 400);
            if (v == null) return null;
            return v.Value > 0.01 ? v : 0;
        }

        /// <summary>
        /// Places one library .cdr (as <see cref="Run"/> does, without asking) and returns the note. An emblem is scaled
        /// evenly to <paramref name="height"/> inches when it is given and above 0. Used by the Library tab in round 3.
        /// </summary>
        internal static string Place(string path, LibraryItem item, double? height = null)
        {
            bool fresh = MonuCadDraw.NewDocumentIfNone();
            int count = Bring(path, item, Title + ": " + MonuCadDraw.Cut(item.Number, 60), fresh, height, null, null);
            Log.Write("library: placed " + item.Kind + " " + item.Number + " v" + item.Version + ", " + count + " shapes" + (height > 0 ? ", " + LibraryResize.Inches(height.Value) + " tall" : ""));
            var name = string.IsNullOrWhiteSpace(item.Name) ? "" : " " + item.Name.Trim();
            return "Placed " + item.Number + name + (height > 0 ? ", " + LibraryResize.Inches(height.Value) + " tall" : "") + ". The granite is gray until you pick one.";
        }

        /// <summary>
        /// Brings a library .cdr onto the drawing layer as one undo step named <paramref name="undo"/>: scaled evenly to
        /// <paramref name="height"/> (when above 0), its middle at <paramref name="at"/> (else the middle of the page),
        /// tagged, gray until a granite is picked, selected. <paramref name="also"/> runs inside the same undo step
        /// afterwards (Replace emblem deletes the old emblem there). <paramref name="keepPlace"/>, when given, is the placing
        /// id the new shapes join (Replace emblem keeps the new emblem part of the placed template the old one belonged to,
        /// so Resize template moves it with the stone: review fix). Returns how many top shapes came in.
        /// </summary>
        internal static int Bring(string path, LibraryItem item, string undo, bool fresh, double? height, (double X, double Y)? at, Action<Document> also,
                                  string keepPlace = null)
        {
            var app = ToolKit.App;
            var target = ToolKit.Doc;
            Document src = null;
            bool opened = false;
            int count = 0;
            try
            {
                src = OpenSource(app, path, out opened);
                try { target.Activate(); } catch { }
                var place = string.IsNullOrWhiteSpace(keepPlace) ? LibraryPlacedTag.NewPlace() : keepPlace;
                var tag = new LibraryPlacedTag { Kind = item.Kind, Number = item.Number, Version = item.Version, Place = place }.ToJson();
                Pieces.RunQuiet(undo, d =>
                {
                    count = Copy(d, src, tag, fresh, height, at);
                    if (count > 0) also?.Invoke(d);
                });
            }
            finally
            {
                if (src != null && opened) { try { src.Dirty = false; src.Close(); } catch (Exception ex) { Log.Write("library: design file not closed: " + ex.Message); } }
                try { target.Activate(); } catch { }
                ToolKit.Redraw();
            }
            if (count == 0) throw new ToolStop("This design has nothing in it to place: " + path);
            return count;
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

        // inside the one undo step: the design's shapes copied onto the drawing layer, sized, placed, tagged, gray, selected
        private static int Copy(Document d, Document src, string tag, bool fresh, double? height, (double X, double Y)? at)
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
            if (height > 0.01 && h > 1e-6)
            {
                // scaled evenly to the height asked for (owner, 2026-12-09: placing an emblem asks for its height)
                double k = height.Value / h;
                made.SetSizeEx(x + w / 2, y + h / 2, w * k, h * k);
                made.GetBoundingBox(out x, out y, out w, out h, false);
            }
            var page = d.ActivePage;
            if (fresh && at == null) MonuCadDraw.FitPage(page, w, h);
            double cx = at?.X ?? page.CenterX, cy = at?.Y ?? page.CenterY;
            made.Move(cx - (x + w / 2), cy - (y + h / 2));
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
            // a file in Old versions: its folder is the one above (review fix: an old emblem came in as a monument)
            if (string.Equals(Path.GetFileName(folderDir), LibraryStore.OldVersions, StringComparison.OrdinalIgnoreCase))
                folderDir = Path.GetDirectoryName(folderDir) ?? "";
            var kindDir = Path.GetDirectoryName(folderDir) ?? "";
            if (it == null)
            {
                bool emblem = string.Equals(Path.GetFileName(kindDir), LibraryItem.KindFolder(LibraryItem.Emblem), StringComparison.OrdinalIgnoreCase);
                it = new LibraryItem { Kind = emblem ? LibraryItem.Emblem : LibraryItem.Monument, Folder = Path.GetFileName(folderDir) };
            }
            it.Number = Path.GetFileNameWithoutExtension(cdrPath);
            return LibraryStore.ShopOnlyByFolder(it);
        }

        internal static string Pick(string root, string title)
        {
            if (ToolDialogs.Scripted != null) return ToolDialogs.Scripted("open", title, root) as string;
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = title, CheckFileExists = true, Multiselect = false,
                Filter = "Shop library design (*.cdr)|*.cdr"
            };
            if (Directory.Exists(root)) dlg.InitialDirectory = root;
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }
    }
}
