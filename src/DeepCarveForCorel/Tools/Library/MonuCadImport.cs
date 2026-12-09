using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Corel.Interop.VGCore;
using Mc = MonuCad;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Import Monu-Cad (Library): one Monu-Cad file at a time into the active page (a new drawing when none is open).
    /// Owner's decisions (2026-12-08, with the follow-up answers): one button, the file type decides; a drawing (.mcd) is
    /// a monument: its outermost outlines become granite pieces (marked "1", no piece type) in the shop's polished shade,
    /// open die/base outlines the import can close along a shared edge are marked as pieces too and listed in the message,
    /// lettering is filled like cut lettering (the Lettering shade, letter holes kept) with the words on the hidden
    /// LETTERING_TEXT layer, and it counts in Letter count and the proof info bar (<see cref="MonuCadWords"/>); an emblem
    /// (.mcc) is one shape, no piece. The message always warns that the lettering spacing may have shifted, plus the
    /// reader's own warnings. The file is read before CorelDRAW is touched; the drawing is one undo step
    /// (<see cref="Pieces.RunQuiet"/>: events off, piece watcher quiet). Monu-Cad's fonts are read where the customer
    /// installed them, never copied.
    /// </summary>
    internal static class MonuCadImport
    {
        internal const string Title = "Import Monu-Cad";
        /// <summary>The customer's own Monu-Cad Fonts folder (Settings; this PC only). Empty: found by itself.</summary>
        internal const string FontsKey = "library.monucad-fonts";
        /// <summary>The folder the last Monu-Cad file was picked from (remembered on this PC).</summary>
        internal const string LastFolderKey = "library.monucad-last";

        /// <summary>The words of the last import's message (null when the pick was cancelled), for the Library tab.</summary>
        internal static string LastResult;

        /// <summary>What the drawing step made, for the message.</summary>
        private sealed class Made
        {
            public readonly List<string> Pieces = new List<string>();
            public readonly List<string> Closed = new List<string>();
            public int Open, ArtOutside, EmblemsOutside, Blocks, Lines, Emblems, Words;
            public bool Fonts;
        }

        internal static void Run(ToolArgs a)
        {
            LastResult = null;
            var path = Pick();
            if (string.IsNullOrWhiteSpace(path)) return;
            var ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ".fnt") throw new ToolStop("This is a Monu-Cad lettering font, not a drawing. Choose a .mcd drawing or a .mcc emblem.");
            if (ext != ".mcd" && ext != ".mcc") throw new ToolStop("Choose a .mcd drawing or a .mcc emblem.");
            if (!File.Exists(path)) throw new ToolStop("This file is not there any more: " + path);
            try { ToolSettings.RememberText(LastFolderKey, Path.GetDirectoryName(path)); } catch { }
            bool emblem = ext == ".mcc";

            // read the file before CorelDRAW is touched
            var fonts = FontsFolder(Path.GetDirectoryName(path));
            Mc.ConvertedDrawing dr;
            try { dr = Mc.MonuCadConverter.Convert(path, new Mc.ConvertOptions { FontsDir = fonts }, fonts == null ? null : new Mc.FontLibrary(fonts)); }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException || ex is EndOfStreamException)
            {
                throw new ToolStop("This Monu-Cad file could not be read (" + ex.Message + ").");
            }
            var plan = MonuCadPlan.Make(dr, emblem);
            if (plan.IsEmpty) throw new ToolStop("Nothing to import: this Monu-Cad file has no drawing in it.");

            bool fresh = MonuCadDraw.NewDocumentIfNone();
            Shape on = null;
            if (emblem && !fresh)
            {
                // an emblem goes on the middle of the one selected shape when it is a granite piece, else on the middle of the page
                try
                {
                    var sel = ToolKit.Selection(0);
                    if (sel != null && sel.Count == 1)
                    {
                        var k = PieceKinds.KindOf(sel[1]);
                        if (k == PieceKind.Marked || k == PieceKind.Builder || k == PieceKind.Granite) on = sel[1];
                    }
                }
                catch { }
            }

            var name = dr.Name ?? Path.GetFileNameWithoutExtension(path);
            var made = new Made { Fonts = fonts != null };
            var clock = Stopwatch.StartNew();
            Pieces.RunQuiet(Title + ": " + MonuCadDraw.Cut(name, 60), d => Draw(d, plan, name, fresh, on, made));
            clock.Stop();
            Log.Write("monucad: " + Path.GetFileName(path) + " pieces=" + made.Pieces.Count + " closed=" + made.Closed.Count + " open=" + made.Open
                + " lettering=" + made.Blocks + " emblems=" + made.Emblems + " words=" + made.Words + " ms=" + clock.ElapsedMilliseconds);

            LastResult = Message(dr, plan, made, emblem, name);
            ToolDialogs.Info(Title, LastResult);
        }

        // ------------------------------------------------------------------ the file and the fonts

        private static string Pick()
        {
            var start = StartFolder();
            if (ToolDialogs.Scripted != null) return ToolDialogs.Scripted("open", Title, start) as string;
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = Title, CheckFileExists = true, Multiselect = false,
                Filter = "Monu-Cad drawing or emblem (*.mcd;*.mcc)|*.mcd;*.mcc"
            };
            if (!string.IsNullOrEmpty(start) && Directory.Exists(start)) dlg.InitialDirectory = start;
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        /// <summary>The folder the last file came from, else the Mcd folder of a Monu-Cad install, else Documents.</summary>
        private static string StartFolder()
        {
            try
            {
                var last = ToolSettings.Text(LastFolderKey);
                if (!string.IsNullOrWhiteSpace(last) && Directory.Exists(last)) return last;
            }
            catch { }
            try
            {
                foreach (var d in Directory.GetDirectories(@"C:\", "MONU-CAD*"))
                {
                    var mcd = Path.Combine(d, "Mcd");
                    if (Directory.Exists(mcd)) return mcd;
                }
            }
            catch { }
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        /// <summary>
        /// The Monu-Cad Fonts folder (owner: found next to the file, else the setting): a Fonts folder beside the file or one
        /// of the folders above it; else the folder in Settings (<see cref="FontsKey"/>) when it holds Mcfonts.lst; else
        /// one found in a Monu-Cad install (C:\MONU-CAD*); else null (lettering is not drawn, the reader warns).
        /// </summary>
        internal static string FontsFolder(string fileDir)
        {
            string hit = null;
            try { hit = Mc.FontLibrary.Find(fileDir); } catch { }
            if (hit != null && !string.IsNullOrEmpty(fileDir))
            {
                var parent = Path.GetDirectoryName(hit.TrimEnd('\\', '/')) ?? "";
                var dir = fileDir.TrimEnd('\\', '/') + "\\";
                if (parent.Length > 0 && dir.StartsWith(parent.TrimEnd('\\', '/') + "\\", StringComparison.OrdinalIgnoreCase)) return hit;
            }
            try
            {
                var set = (ToolSettings.Text(FontsKey) ?? "").Trim();
                if (set.Length > 0 && IsFontsFolder(set)) return set;
            }
            catch { }
            return hit;
        }

        /// <summary>True for a folder holding Monu-Cad's font list (Mcfonts.lst or Mcfonts.lst-full).</summary>
        internal static bool IsFontsFolder(string dir)
        {
            try { return Directory.Exists(dir) && (File.Exists(Path.Combine(dir, "Mcfonts.lst")) || File.Exists(Path.Combine(dir, "Mcfonts.lst-full"))); }
            catch { return false; }
        }

        // ------------------------------------------------------------------ drawing (inside the one undo step)

        private static void Draw(Document d, MonuCadPlan plan, string name, bool fresh, Shape on, Made res)
        {
            var page = d.ActivePage;
            if (fresh) MonuCadDraw.FitPage(page, plan.Bounds[2] - plan.Bounds[0], plan.Bounds[3] - plan.Bounds[1]);
            var layer = MonuCadDraw.DrawingLayer(d);
            Layer active = null;
            try { active = d.ActiveLayer; } catch { }
            // a new drawing's page is sized round the whole drawing, so the whole drawing is centered on it (centering the
            // pieces would push an emblem base or a far base off the page); an open page gets the pieces on its middle
            var at = on != null ? MonuCadDraw.CenterOnShape(on, plan.Cx, plan.Cy)
                : fresh ? MonuCadDraw.CenterOnPage(page, (plan.Bounds[0] + plan.Bounds[2]) / 2, (plan.Bounds[1] + plan.Bounds[3]) / 2)
                : MonuCadDraw.CenterOnPage(page, plan.Cx, plan.Cy);
            double dx = at.Dx, dy = at.Dy;

            var made = new List<Shape>();
            var tops = new List<Shape>();
            Layer text = null;
            bool textMade = false;
            try
            {
                if (plan.Emblem)
                {
                    var all = plan.Emblems.SelectMany(b => b.Paths).ToList();
                    var s = MonuCadDraw.DrawGroup(layer, d, all, "Emblem " + MonuCadDraw.Cut(name, 40), dx, dy, made);
                    if (s != null) { tops.Add(s); res.Emblems++; MarkEmblem(s); }
                }
                else
                {
                    // granite pieces: the outermost closed outlines
                    var pieces = new List<Shape>();
                    foreach (var p in plan.Pieces)
                    {
                        var s = MonuCadDraw.Draw(layer, d, p, dx, dy);
                        if (s == null) continue;
                        made.Add(s);
                        pieces.Add(s);
                    }

                    // open die/base outlines: closed along the shared edge (CorelDRAW's boundaries, as Repair a DXF import
                    // does); what closes becomes a piece too (owner: yes), what stays open is left as a line
                    var lines = new List<Shape>();
                    foreach (var p in plan.Candidates)
                    {
                        var s = MonuCadDraw.Draw(layer, d, p, dx, dy);
                        if (s == null) continue;
                        made.Add(s);
                        LinesGeometry.CuttingOutline(s);
                        lines.Add(s);
                    }
                    var closed = new List<Shape>();
                    var open = new List<Shape>();
                    if (lines.Count > 0)
                    {
                        // CorelDRAW makes the boundaries on the active layer: the drawing layer, while it closes them
                        try { layer.Activate(); } catch { }
                        List<Shape> after;
                        try { after = LinesGeometry.CloseSharedEdges(pieces.Concat(lines).ToList()); }
                        finally { if (active != null) { try { active.Activate(); } catch { } } }
                        foreach (var s in after)
                        {
                            if (pieces.Contains(s)) continue;
                            if (lines.Contains(s)) { open.Add(s); continue; }
                            made.Add(s);
                            closed.Add(s);
                        }
                    }

                    foreach (var s in pieces.Concat(closed))
                    {
                        // no name on the piece (it would be the piece's label on proofs); the message names it by size
                        var label = MonuCadDraw.SizeLabel(s);
                        MonuCadDraw.PieceLook(s);
                        res.Pieces.Add(label);
                        if (closed.Contains(s)) res.Closed.Add(label);
                        tops.Add(s);
                    }
                    foreach (var s in open)
                    {
                        try { s.Name = "Monu-Cad open outline"; } catch { }
                        tops.Add(s);
                        res.Open++;
                    }

                    // the pieces' boxes, for which piece the art and emblems ride on
                    var boxes = new List<double[]>();
                    foreach (var s in pieces.Concat(closed))
                    {
                        try { s.GetBoundingBox(out var x, out var y, out var w, out var h); boxes.Add(new[] { x, y, x + w, y + h }); }
                        catch { boxes.Add(new double[] { 0, 0, 0, 0 }); }
                    }

                    // art: one curve per piece it lies on (so it rides on that piece), the rest as one curve
                    var byPiece = new Dictionary<int, List<Mc.PathPrim>>();
                    foreach (var p in plan.Art)
                    {
                        var b = MonuCadDraw.Box(p);
                        int i = MonuCadPlan.OwnerOf(new[] { b[0] + dx, b[1] + dy, b[2] + dx, b[3] + dy }, boxes);
                        if (!byPiece.TryGetValue(i, out var list)) byPiece[i] = list = new List<Mc.PathPrim>();
                        list.Add(p);
                    }
                    foreach (var kv in byPiece.OrderBy(k => k.Key < 0 ? int.MaxValue : k.Key))
                    {
                        bool outside = kv.Key < 0 && boxes.Count > 0;
                        var s = MonuCadDraw.DrawLines(layer, d, kv.Value, outside ? "Monu-Cad lines outside the stone" : "Monu-Cad art", dx, dy, made);
                        if (s == null) continue;
                        tops.Add(s);
                        if (outside) res.ArtOutside += kv.Value.Count;
                    }

                    // emblems: one group each
                    foreach (var b in plan.Emblems)
                    {
                        var s = MonuCadDraw.DrawGroup(layer, d, b.Paths, "Emblem", dx, dy, made);
                        if (s == null) continue;
                        tops.Add(s);
                        res.Emblems++;
                        MarkEmblem(s);
                        if (boxes.Count == 0) continue;
                        try
                        {
                            s.GetBoundingBox(out var x, out var y, out var w, out var h);
                            if (MonuCadPlan.OwnerOf(new[] { x, y, x + w, y + h }, boxes) < 0) res.EmblemsOutside++;
                        }
                        catch { }
                    }

                    // lettering: each block filled like cut lettering, carrying its words and line heights for the count
                    foreach (var b in plan.Lettering)
                    {
                        var words = b.Words;
                        var s = MonuCadDraw.DrawLettering(layer, d, b.Paths, words, b.LinesHeight, dx, dy, made, out bool filled);
                        if (s == null) continue;
                        tops.Add(s);
                        if (!filled || words.Length == 0) continue;     // a frame alone (font missing): not lettering that counts
                        ToolKit.SetTag(s, MonuCadWords.HeightsTag, b.Heights);
                        res.Blocks++;
                        res.Lines += words.Split('\n').Length;
                    }

                    // the words on the hidden LETTERING_TEXT layer (opened while drawing, then hidden, locked, off print)
                    if (plan.Texts.Count > 0)
                    {
                        try { textMade = page.Layers.Find(MonuCadDraw.TextLayerName) == null; } catch { textMade = true; }
                        Layer keep = null;
                        try { keep = d.ActiveLayer; } catch { }
                        text = MonuCadDraw.OpenTextLayer(page, keep);
                        foreach (var t in plan.Texts)
                            if (MonuCadDraw.DrawWords(text, t, plan.WordsX(t), dx, dy, made) != null) res.Words++;
                        MonuCadDraw.HideTextLayer(text);
                    }
                }

                foreach (var s in tops) { try { ToolKit.SetTag(s, MonuCadDraw.SourceTag, name); } catch { } }
                // all of it selected, so one drag moves the import (a second import is centered too and may overlap)
                if (tops.Count > 0) { try { LinesGeometry.Range(tops).CreateSelection(); } catch { } }
            }
            catch
            {
                MonuCadDraw.DeleteAll(made);
                if (text != null)
                {
                    if (textMade) { try { text.Delete(); } catch { MonuCadDraw.HideTextLayer(text); } }
                    else MonuCadDraw.HideTextLayer(text);
                }
                throw;
            }
        }

        /// <summary>Owner Q3, 2026-12-08: Import Monu-Cad marks each emblem group it draws as an emblem by itself (the tag
        /// of Mark as emblem). A mark that can't be written is logged; the import goes on.</summary>
        private static void MarkEmblem(Shape s)
        {
            try { ToolKit.SetTag(s, Emblems.Tag, Emblems.MarkedValue); }
            catch (Exception ex) { Log.Write("monu-cad: emblem not marked: " + ex.Message); }
        }

        // ------------------------------------------------------------------ the message

        /// <summary>
        /// The message after an import, in this order: the lettering warning (every drawing), the reader's warnings in plain
        /// words, what happened to the outlines, and what came in.
        /// </summary>
        private static string Message(Mc.ConvertedDrawing dr, MonuCadPlan plan, Made m, bool emblem, string name)
        {
            var parts = new List<string>();
            if (!emblem)
                parts.Add("Check the lettering before cutting: Monu-Cad's letter spacing may have shifted in the import. "
                    + "Check the spacing of every line against the Monu-Cad drawing."
                    + (plan.Texts.Count > 0 ? " The words are on the hidden LETTERING_TEXT layer." : ""));

            bool fontMissing = !m.Fonts;
            foreach (var w in dr.Warnings ?? new List<string>())
            {
                var line = Plain(w, out bool font);
                fontMissing |= font;
                if (font && !m.Fonts) continue;     // no fonts folder at all: one line below says so
                if (line != null) parts.Add(line);
            }
            if (!m.Fonts && plan.Lettering.Count > 0)
                parts.Add("No Monu-Cad fonts folder was found, so the lettering is not drawn (the words are on the hidden LETTERING_TEXT layer).");
            if (fontMissing && plan.Lettering.Count > 0)
                parts.Add("Lettering that is not drawn is not counted in Letter count or the proof info bar. "
                    + "Set your Monu-Cad fonts folder in Settings > Shop > Folders on this PC, then import again.");

            if (!emblem)
            {
                if (m.Closed.Count > 0)
                    parts.Add(Count(m.Closed.Count, "outline was", "outlines were") + " open and closed along a shared edge, and marked as granite "
                        + (m.Closed.Count == 1 ? "piece" : "pieces") + ": " + string.Join(", ", m.Closed) + ". Check "
                        + (m.Closed.Count == 1 ? "it" : "them") + " against the Monu-Cad drawing.");
                if (m.Open > 0)
                    parts.Add(Count(m.Open, "outline stays", "outlines stay") + " open (Monu-Cad open outline): close "
                        + (m.Open == 1 ? "it" : "them") + " and use Mark as granite piece if " + (m.Open == 1 ? "it is" : "they are") + " granite.");
                if (m.Pieces.Count == 0)
                    parts.Add("No granite piece found: select the stone outline and use Mark as granite piece.");
                if (m.ArtOutside > 0)
                    parts.Add("Some lines lie outside the granite pieces (Monu-Cad lines outside the stone): check them.");
                if (m.EmblemsOutside > 0)
                    parts.Add(Count(m.EmblemsOutside, "emblem lies", "emblems lie") + " outside the granite pieces. If "
                        + (m.EmblemsOutside == 1 ? "it is" : "one is") + " a base or a stone, close it and use Mark as granite piece.");
                parts.Add((m.Pieces.Count > 0
                        ? Count(m.Pieces.Count, "granite piece", "granite pieces") + " marked (use Not a granite piece for any that is not granite), "
                        : "No granite pieces marked, ")
                    + Count(m.Lines, "lettering line", "lettering lines") + ", " + Count(m.Emblems, "emblem", "emblems") + ".");
            }
            else
            {
                parts.Add(m.Emblems > 0 ? "The emblem came in as one shape, Emblem " + MonuCadDraw.Cut(name, 40) + "." : "The emblem had nothing to draw.");
            }
            return string.Join("\n\n", parts);
        }

        /// <summary>A reader's warning in plain words; <paramref name="font"/> is true when it is about a missing font.</summary>
        internal static string Plain(string w, out bool font)
        {
            font = false;
            w = (w ?? "").Trim();
            if (w.Length == 0) return null;
            if (w.StartsWith("missing font ", StringComparison.Ordinal))
            {
                font = true;
                return "The Monu-Cad font \"" + w.Substring(13) + "\" was not found, so its lettering is not drawn (the words are on the hidden LETTERING_TEXT layer).";
            }
            if (w.StartsWith("no letter ", StringComparison.Ordinal))
            {
                int q = w.LastIndexOf(" in ", StringComparison.Ordinal);
                if (q > 10) return "The Monu-Cad font " + w.Substring(q + 4) + " has no letter " + w.Substring(10, q - 10) + ": a space was left for it.";
            }
            if (w.StartsWith("missing emblem ", StringComparison.Ordinal))
                return "The emblem " + w.Substring(15) + " is not in this Monu-Cad file, so it is not drawn.";
            return char.ToUpperInvariant(w[0]) + w.Substring(1) + ".";
        }

        private static string Count(int n, string one, string many) => n + " " + (n == 1 ? one : many);
    }
}
