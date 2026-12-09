using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.ShapeBuilder;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Save as template and Save as emblem (Library): the selection goes into the shop library as a .cdr, a 256 px PNG
    /// thumbnail and a details file (<see cref="LibraryItem"/>). The selection is copied into a temporary document, which is
    /// made gray (owner, 2026-12-09: a template comes in gray until a granite is picked), pictured, saved and closed; the
    /// user's drawing is never changed. Only a DeepCarve admin saves, as in the Shape Builder.
    /// </summary>
    internal static class LibrarySave
    {
        internal const string TemplateTitle = "Save as template", EmblemTitle = "Save as emblem";
        internal const string NeedStone = "Select the whole stone (its pieces, lettering and art) first.";

        /// <summary>The longest side of the thumbnail (pixels).</summary>
        internal const int ThumbPixels = 256;

        internal static void Template(ToolArgs a) => Run(LibraryItem.Monument, a);
        internal static void Emblem(ToolArgs a) => Run(LibraryItem.Emblem, a);

        /// <summary>
        /// What the Library tab's save form starts with for the selection (round 3): the design number (the placed design's
        /// number, else the Monu-Cad file name, else the drawing's name; owner, 2026-12-09), the folder to pick (Monu-Cad for a
        /// shop-only item), and whether it is shop only. Reads only; nothing selected gives an empty number.
        /// </summary>
        internal static object Suggest(string kind)
        {
            Document doc = null;
            try { doc = ToolKit.Doc; } catch (ToolStop) { }
            if (doc == null) return new { number = "", folder = (string)null, shopOnly = false, selected = 0 };
            ShapeRange sel = null;
            try { sel = doc.SelectionRange; } catch { }
            if (sel == null || sel.Count == 0)
                return new { number = LibraryStore.SuggestNumber(null, SafeDocName(doc)), folder = (string)null, shopOnly = false, selected = 0 };
            var tops = FillsActions.List(sel);
            var facts = ToolKit.Look(d => Read(sel, tops));
            string number = facts.Placed;
            if (string.IsNullOrEmpty(number)) number = LibraryStore.SuggestNumber(facts.MonuCad, SafeDocName(doc));
            bool shopOnly = facts.ShopOnly;
            if (!shopOnly && facts.PlacedItems.Count > 0)
            {
                // a placed shop-only design whose Monu-Cad tags were lost (review fix); only when the library answers
                try { var root = LibraryStore.Root; LibraryStore.MustReach(root); shopOnly = MustBeShopOnly(facts, root, null); }
                catch (ToolStop) { }
            }
            return new { number = number ?? "", folder = shopOnly ? LibraryStore.MonuCadFolder : null, shopOnly, selected = tops.Count };
        }

        /// <summary>The Shape Builder's refusal words, about the shop library.</summary>
        internal static string NotAdminText
        {
            get
            {
                string t = null;
                try { t = ShapeBuilderTools.NotAdminText; } catch { }
                return (t ?? SbStore.NotAdmin).Replace("save shapes and lists in the Shape Builder", "save to the shop library");
            }
        }

        /// <summary>Saving, replacing and deleting in the shop library: a DeepCarve admin only (as in the Shape Builder).</summary>
        internal static void MustBeAdmin()
        {
            bool admin = false;
            try { admin = ShapeBuilderTools.Admin; } catch { }
            if (!admin) throw new ToolStop(NotAdminText);
        }

        /// <summary>What the selection holds, read before anything is saved.</summary>
        private sealed class Facts
        {
            public double Width, Height;
            public int Pieces, Emblems;
            public LibraryItem.Size Main;
            public bool ShapeBuilder, ShopOnly;
            public string MonuCad, Placed;
            /// <summary>Every library design placed in the selection (kind, number), from the library tags.</summary>
            public HashSet<(string Kind, string Number)> PlacedItems = new HashSet<(string, string)>();
            public List<LibraryItem.Lettering> Letters = new List<LibraryItem.Lettering>();
        }

        /// <summary>
        /// True when the selection must be saved shop only: it carries a Monu-Cad tag, or a design placed in it is shop only
        /// in the library (its tags may have been lost by ungrouping, combining or welding), or it goes into a Monu-Cad
        /// folder (review fix; owner, 2026-12-09: Monu-Cad items are for use in the shop only, never synced).
        /// </summary>
        private static bool MustBeShopOnly(Facts facts, string root, string folder)
        {
            if (facts.ShopOnly || LibraryStore.IsMonuCadFolder(folder)) return true;
            foreach (var p in facts.PlacedItems)
            {
                try { if (LibraryStore.IsShopOnly(root, p.Kind, p.Number)) return true; }
                catch (Exception ex) { Log.Write("library: shop-only check not made for " + p.Number + ": " + ex.Message); }
            }
            return false;
        }

        private static void Run(string kind, ToolArgs a)
        {
            bool page = LibraryTools.FromPage(a);
            bool emblem = kind == LibraryItem.Emblem;
            var title = emblem ? EmblemTitle : TemplateTitle;
            MustBeAdmin();
            var doc = ToolKit.Doc;
            var sel = ToolKit.Selection(1, emblem ? "Select the emblem first." : NeedStone);
            var tops = FillsActions.List(sel);
            var facts = ToolKit.Look(d => Read(sel, tops));
            if (!emblem && facts.Pieces == 0) throw new ToolStop(NeedStone);

            var root = LibraryStore.Root;
            LibraryStore.MustReach(root);
            try { LibraryStore.EnsureStarting(root); } catch (Exception ex) { throw new ToolStop(LibraryStore.CantReach(root) + " (" + ex.Message + ")"); }
            var folders = LibraryStore.Folders(root, kind);
            if (folders.Count == 0)
                throw new ToolStop("There are no folders in " + LibraryStore.KindDir(root, kind) + ". Make one in Explorer first.");

            // the form: design number (owner, 2026-12-09: the file name for now), name, folder, tags
            int pick = 0;
            bool shopOnly = MustBeShopOnly(facts, root, null);
            if (shopOnly) { int mc = folders.FindIndex(LibraryStore.IsMonuCadFolder); if (mc >= 0) pick = mc; }
            string suggested = facts.Placed;
            if (string.IsNullOrEmpty(suggested)) suggested = LibraryStore.SuggestNumber(facts.MonuCad, SafeDocName(doc));
            Dictionary<string, object> r;
            if (page)
            {
                // the Library tab's own form (round 3): its values, the folder by name
                var asked = (LibraryTools.Text(a, "folder") ?? "").Trim();
                int at = folders.FindIndex(f => f.Equals(asked, StringComparison.OrdinalIgnoreCase));
                if (at < 0) throw new ToolStop("There is no folder \"" + asked + "\" in " + LibraryStore.KindDir(root, kind) + ". Pick one from the list.");
                r = new Dictionary<string, object>
                {
                    ["number"] = LibraryTools.Text(a, "number"), ["name"] = LibraryTools.Text(a, "name"),
                    ["folder"] = at, ["tags"] = LibraryTools.Text(a, "tags")
                };
            }
            else
            {
                r = ToolDialogs.Form(title,
                    (emblem ? "Saves the selection as an emblem" : "Saves the selection as a monument template") + " in the shop library ("
                    + LibraryStore.KindDir(root, kind) + "). Your drawing is not changed.",
                    new FormField { Key = "number", Label = "Design number", Kind = "text", Value = suggested ?? "",
                        Help = "The file name in the library. Filled in from the file the design came from: type over it if needed." },
                    new FormField { Key = "name", Label = "Name", Kind = "text", Value = "" },
                    new FormField { Key = "folder", Label = "Folder", Kind = "choice", Options = folders.ToArray(), Value = pick },
                    new FormField { Key = "tags", Label = "Tags", Kind = "text", Value = "", Help = "Words to search by, with commas between them." });
                if (r == null) return;
            }

            var number = LibraryStore.SafeName(r["number"] as string);
            if (number.Length == 0) throw new ToolStop("Type a design number. It becomes the file name in the shop library.");
            int fi = r["folder"] is int i ? i : 0;
            var folder = folders[Math.Max(0, Math.Min(folders.Count - 1, fi))];

            var item = new LibraryItem
            {
                Kind = kind, Number = number, Name = ((r["name"] as string) ?? "").Trim(), Folder = folder,
                Tags = LibraryStore.Tags(r["tags"] as string),
                Width = Math.Round(facts.Width, 3), Height = Math.Round(facts.Height, 3),
                Main = emblem ? null : facts.Main, Pieces = emblem ? 0 : facts.Pieces,
                Letters = facts.Letters, Emblems = emblem ? Math.Max(1, facts.Emblems) : facts.Emblems,
                Source = facts.ShapeBuilder ? "shapebuilder" : facts.MonuCad != null ? "monucad" : "drawn",
                SourceFile = facts.MonuCad,
                // owner, 2026-12-09: Monu-Cad emblems are for use in the shop only, never synced (also when the Monu-Cad tags
                // were lost, or it goes into a Monu-Cad folder: review fix)
                ShopOnly = shopOnly || MustBeShopOnly(facts, root, folder),
                Saved = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
                SavedBy = SafeUser()
            };

            var old = LibraryStore.Read(LibraryStore.FileOf(root, item, ".json"));
            bool there = old != null || File.Exists(LibraryStore.FileOf(root, item, ".cdr"));
            var replaceWords = "Design " + number + " is already there. Replace it? The old one is kept in Old versions.";
            if (there && page && !LibraryTools.Flag(a, "replace")) { LibraryTools.LastAsk = replaceWords; return; }   // the tab asks, then tries again
            if (there && !page && !ToolDialogs.Confirm(title, replaceWords, "Replace", "Cancel"))
                return;
            LibraryStore.Merge(item, old);
            if (there && old == null) item.Version = 2;

            try
            {
                WriteFiles(doc, sel, root, item);
                LibraryStore.Commit(root, item, old?.Version ?? 1);
            }
            catch (Exception ex)
            {
                LibraryStore.DropSaving(root, item);
                if (ex is ToolStop) throw;
                Log.Write("library: save failed: " + ex);
                throw new ToolStop("The design could not be saved in the shop library (" + ex.Message + ").");
            }
            Log.Write("library: saved " + kind + " " + number + " v" + item.Version + " in " + folder + (item.ShopOnly ? " (shop only)" : ""));

            var note = "Saved " + LibraryItem.KindWord(kind) + " " + number + " in " + LibraryItem.KindFolder(kind) + " > " + folder + "."
                + (item.Version > 1 ? " The old one is in Old versions." : "")
                + " The library copy is gray until a granite is picked.";
            if (item.ShopOnly) note += "\n\nIt came from Monu-Cad (or is in a Monu-Cad folder), so it is marked Shop only: it stays in this shop and is never synced.";
            LibraryTools.Done(a, title, note);
        }

        // ------------------------------------------------------------------ reading the selection (no changes)

        private static Facts Read(ShapeRange sel, List<Shape> tops)
        {
            var f = new Facts();
            try { sel.GetBoundingBox(out _, out _, out f.Width, out f.Height, false); } catch { }
            double best = -1;
            foreach (var t in tops)
            {
                PieceKind? k = null;
                try { k = PieceKinds.KindOf(t); } catch { }
                if (k == PieceKind.Marked || k == PieceKind.Builder || k == PieceKind.Granite)
                {
                    f.Pieces++;
                    try
                    {
                        t.GetBoundingBox(out _, out _, out double w, out double h);
                        if (w * h > best) { best = w * h; f.Main = new LibraryItem.Size { W = Math.Round(w, 3), H = Math.Round(h, 3) }; }
                    }
                    catch { }
                }
                try { if (LibraryEmblems.IsEmblem(t)) f.Emblems++; } catch { }
                var p = LibraryPlacedTag.FromJson(ToolKit.GetTag(t, LibraryPlacedTag.TagName));
                if (p != null && !string.IsNullOrEmpty(p.Number))
                {
                    if (f.Placed == null) f.Placed = p.Number;
                    f.PlacedItems.Add((p.Kind == LibraryItem.Emblem ? LibraryItem.Emblem : LibraryItem.Monument, p.Number));
                }
                foreach (var s in Walk(t, 0))
                {
                    if (ToolKit.GetTag(s, SbDraw.Tag) != null) f.ShapeBuilder = true;
                    var mc = ToolKit.GetTag(s, MonuCadDraw.SourceTag);
                    if (mc != null)
                    {
                        f.ShopOnly = true;
                        if (f.MonuCad == null && mc.Trim().Length > 0) f.MonuCad = mc.Trim();
                    }
                    var words = ToolKit.GetTag(s, MonuCadDraw.WordsTag);
                    if (!string.IsNullOrWhiteSpace(words) && ToolKit.GetTag(s, MonuCadDraw.SourceTag) != null)
                        f.Letters.Add(new LibraryItem.Lettering { Role = "monucad", Words = words.Trim() });
                }
            }

            // the lettering by role: the role the lettering tools tagged, else the guess (no check window yet)
            try
            {
                var texts = tops.SelectMany(t => Walk(t, 0)).Where(IsText).ToList();
                if (texts.Count > 0)
                    foreach (var l in LetteringRoles.Guess(texts))
                    {
                        var w = (l.Words ?? "").Trim();
                        if (w.Length == 0) continue;
                        f.Letters.Add(new LibraryItem.Lettering { Role = LetteringRoles.TagValue(l.Role) ?? "other", Words = w });
                    }
            }
            catch (Exception ex) { Log.Write("library: lettering not read: " + ex.Message); }
            return f;
        }

        /// <summary>A shape and everything inside its groups.</summary>
        internal static IEnumerable<Shape> Walk(Shape s, int depth)
        {
            if (s == null || depth > 30) yield break;
            yield return s;
            if (!ToolKit.IsGroup(s)) yield break;
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids)
                foreach (var x in Walk(c, depth + 1)) yield return x;
        }

        private static bool IsText(Shape s)
        {
            try { return s.Type == cdrShapeType.cdrTextShape; } catch { return false; }
        }

        private static string SafeDocName(Document d)
        {
            try { return ToolPaths.DocName(d); } catch { return ""; }
        }

        private static string SafeUser()
        {
            try { return Environment.UserName; } catch { return ""; }
        }

        // ------------------------------------------------------------------ the files

        /// <summary>
        /// The selection copied into a temporary document: the library tag taken off, the stone parts gray with the granite
        /// pending, a thumbnail, the .cdr; then the copy is closed without asking and the user's document and selection come
        /// back. Written as "&lt;number&gt;.saving.*" beside the final files (<see cref="LibraryStore.Commit"/> swaps them in).
        /// </summary>
        private static void WriteFiles(Document doc, ShapeRange sel, string root, LibraryItem item)
        {
            Directory.CreateDirectory(LibraryStore.FolderDir(root, item.Kind, item.Folder));
            var cdr = LibraryStore.SavingFile(root, item, ".cdr");
            var png = LibraryStore.SavingFile(root, item, ".png");
            try
            {
                try { SaveCopy(sel, true, cdr, png); }
                catch (Exception ex) when (!(ex is ToolStop))
                {
                    // a temporary document CorelDRAW will not save: once more with an ordinary (briefly shown) copy
                    Log.Write("library: temporary copy not saved (" + ex.Message + "), trying an ordinary copy");
                    SaveCopy(sel, false, cdr, png);
                }
            }
            finally
            {
                try { doc.Activate(); } catch { }
                try { sel.CreateSelection(); } catch { }
                ToolKit.Redraw();
            }
            if (!File.Exists(cdr)) throw new ToolStop("CorelDRAW did not save the design in the shop library folder.");
            LibraryStore.Write(item, LibraryStore.SavingFile(root, item, ".json"));
        }

        private static void SaveCopy(ShapeRange sel, bool temporary, string cdr, string png)
        {
            Document tmp = null;
            try
            {
                tmp = sel.CreateDocumentFrom(temporary);
                if (tmp == null) throw new ToolStop("CorelDRAW could not make a copy of the selection to save.");
                tmp.Unit = cdrUnit.cdrInch;
                var shapes = FillsActions.List(tmp.ActivePage.Shapes.All());
                // the library tag belongs to a placing, never to the saved design; an emblem keeps a lasting emblem mark so it
                // is still an emblem when the design is placed again (review fix; owner, 2026-12-09: emblems keep their size
                // on a smaller stone and grow evenly on a larger one)
                foreach (var t in shapes)
                    foreach (var s in Walk(t, 0))
                    {
                        try { if (LibraryEmblems.IsEmblem(s)) ToolKit.SetTag(s, LibraryEmblems.LibraryEmblemTag, "1"); } catch { }
                        try { ToolKit.SetTag(s, LibraryPlacedTag.TagName, null); } catch { }
                    }
                // gray until a granite is picked (owner, 2026-12-09)
                FillsGranite.MakePending(shapes);
                try { tmp.ClearSelection(); tmp.ActivePage.Shapes.All().CreateSelection(); } catch { }
                try { Thumbnail(tmp, png); }
                catch (Exception ex) { Log.Write("library: thumbnail not made: " + ex.Message); }
                if (File.Exists(cdr)) File.Delete(cdr);
                tmp.SaveAs(cdr);
                DropBackup(cdr);
            }
            finally
            {
                if (tmp != null) { try { tmp.Dirty = false; tmp.Close(); } catch (Exception ex) { Log.Write("library: temporary copy not closed: " + ex.Message); } }
            }
        }

        // CorelDRAW's "make a backup on save" may leave Backup_of_<name>.cdr beside the file: not part of the library
        private static void DropBackup(string cdr)
        {
            try
            {
                var b = Path.Combine(Path.GetDirectoryName(cdr) ?? "", "Backup_of_" + Path.GetFileName(cdr));
                if (File.Exists(b)) File.Delete(b);
            }
            catch { }
        }

        /// <summary>The selected shapes of <paramref name="tmp"/> as a PNG whose longest side is <see cref="ThumbPixels"/>.</summary>
        private static void Thumbnail(Document tmp, string file)
        {
            var all = tmp.ActivePage.Shapes.All();
            all.GetBoundingBox(out _, out _, out double w, out double h, false);
            double longest = Math.Max(w, h);
            if (longest <= 0.001) return;
            int pw = w >= h ? ThumbPixels : Math.Max(1, (int)Math.Round(ThumbPixels * w / h));
            int ph = h >= w ? ThumbPixels : Math.Max(1, (int)Math.Round(ThumbPixels * h / w));
            int ppi = Math.Max(1, (int)Math.Ceiling(ThumbPixels / longest));
            if (File.Exists(file)) File.Delete(file);
            var f = tmp.ExportBitmap(file, cdrFilter.cdrPNG, cdrExportRange.cdrSelection, cdrImageType.cdrRGBColorImage,
                pw, ph, ppi, ppi, cdrAntiAliasingType.cdrNormalAntiAliasing, false, true, true, false,
                cdrCompressionType.cdrCompressionNone, null, null);
            f.Finish();
        }
    }
}
