using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Corel.Interop.VGCore;
using Sf = SignFiles;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Import Flexi (Library; owner, 2026-12-12: "add the import flexi into the library menu next to the import
    /// monucad"): one sign-shop file at a time into the active page (a new drawing when none is open). Reads a FlexiSIGN
    /// document (.fs) and the files sign programs export: EPS (.eps, also Gerber OMEGA's), plot files (.plt) and CASmate
    /// (.scv), with the readers of the owner's sign-file converter (<see cref="Sf.SignReader"/>). True size, in inches.
    /// Everything comes in as ONE shape (each layer of the file one curve with the cutting outline, grouped when there
    /// are several), centered on the page, or on the one selected granite piece; nothing is marked as a granite piece or
    /// an emblem. The file is read before CorelDRAW is touched; the drawing is one undo step.
    /// </summary>
    internal static class FlexiImport
    {
        internal const string Title = "Import Flexi";
        /// <summary>The folder the last file was picked from (remembered on this PC).</summary>
        internal const string LastFolderKey = "library.flexi-last";
        /// <summary>On the top shape the import makes: the file's name.</summary>
        internal const string SourceTag = "DeepCarveFlexi";

        /// <summary>The words of the last import's message (null when the pick was cancelled), for the Library tab.</summary>
        internal static string LastResult;

        internal static void Run(ToolArgs a)
        {
            LastResult = null;
            var path = Pick();
            if (string.IsNullOrWhiteSpace(path)) return;
            var ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ".mcd" || ext == ".mcc") throw new ToolStop("This is a Monu-Cad file: use Import Monu-Cad.");
            if (!Sf.SignReader.Reads(path)) throw new ToolStop("Choose a Flexi document (.fs), or an .eps, .plt or .scv file.");
            if (!File.Exists(path)) throw new ToolStop("This file is not there any more: " + path);
            try { ToolSettings.RememberText(LastFolderKey, Path.GetDirectoryName(path)); } catch { }

            // read the file before CorelDRAW is touched
            Sf.SignDrawing dr;
            try { dr = Sf.SignReader.Read(path); }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException || ex is EndOfStreamException)
            {
                throw new ToolStop("This file could not be read (" + ex.Message + ").");
            }
            var name = Path.GetFileNameWithoutExtension(path);
            if (dr.Bounds == null)
                throw new ToolStop("Nothing to import: " + Path.GetFileName(path) + " has no outlines in it."
                    + (dr.Notes.Count > 0 ? " " + string.Join(" ", dr.Notes.Select(Plain)) : ""));

            bool fresh = MonuCadDraw.NewDocumentIfNone();
            Shape on = null;
            if (!fresh)
            {
                // on the middle of the one selected shape when it is a granite piece, else on the middle of the page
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

            int curves = 0;
            var clock = Stopwatch.StartNew();
            Pieces.RunQuiet(Title + ": " + MonuCadDraw.Cut(name, 60), d => curves = Draw(d, dr, name, fresh, on));
            clock.Stop();
            Log.Write("flexi: " + Path.GetFileName(path) + " kind=" + dr.Kind + " outlines=" + dr.Outlines.Count + " open=" + dr.OpenCount
                + " curves=" + curves + " ms=" + clock.ElapsedMilliseconds);

            LastResult = Message(dr, name, on != null);
            ToolDialogs.Info(Title, LastResult);
        }

        // ------------------------------------------------------------------ the file

        private static string Pick()
        {
            var start = StartFolder();
            if (ToolDialogs.Scripted != null) return ToolDialogs.Scripted("open", Title, start) as string;
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = Title, CheckFileExists = true, Multiselect = false,
                Filter = "Flexi and sign files (*.fs;*.eps;*.plt;*.scv)|*.fs;*.eps;*.plt;*.scv"
                       + "|FlexiSIGN document (*.fs)|*.fs|EPS export (*.eps)|*.eps|Plot file (*.plt)|*.plt|CASmate (*.scv)|*.scv"
            };
            if (!string.IsNullOrEmpty(start) && Directory.Exists(start)) dlg.InitialDirectory = start;
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        /// <summary>The folder the last file came from, else Documents.</summary>
        private static string StartFolder()
        {
            try
            {
                var last = ToolSettings.Text(LastFolderKey);
                if (!string.IsNullOrWhiteSpace(last) && Directory.Exists(last)) return last;
            }
            catch { }
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        // ------------------------------------------------------------------ drawing (inside the one undo step)

        /// <summary>Draws the file: one curve per layer, grouped when there are several; returns how many curves.</summary>
        private static int Draw(Document d, Sf.SignDrawing dr, string name, bool fresh, Shape on)
        {
            var b = dr.Bounds;
            double cx = (b[0] + b[2]) / 2, cy = (b[1] + b[3]) / 2;
            var page = d.ActivePage;
            if (fresh) MonuCadDraw.FitPage(page, b[2] - b[0], b[3] - b[1]);
            var layer = MonuCadDraw.DrawingLayer(d);
            var at = on != null ? MonuCadDraw.CenterOnShape(on, cx, cy) : MonuCadDraw.CenterOnPage(page, cx, cy);

            var made = new List<Shape>();
            try
            {
                foreach (var g in dr.Outlines.GroupBy(o => o.Layer ?? ""))
                {
                    var path = new ShapesPath();
                    bool any = false;
                    foreach (var o in g) any |= Append(path, o.Sub, at.Dx, at.Dy);
                    if (!any) continue;
                    var s = layer.CreateCurve(path.ToCurve(d));
                    made.Add(s);
                    LinesGeometry.CuttingOutline(s);
                    try { s.Name = MonuCadDraw.Cut(g.Key.Length > 0 ? g.Key : name, 40); } catch { }
                }
                if (made.Count == 0) throw new ToolStop("Nothing to import: the outlines in this file could not be drawn.");
                int curves = made.Count;
                var top = made.Count == 1 ? made[0] : LinesGeometry.Range(made).Group();
                if (top != made[0]) made.Add(top);
                try { top.Name = MonuCadDraw.Cut(dr.Kind + " " + name, 50); } catch { }
                try { ToolKit.SetTag(top, SourceTag, name); } catch { }
                try { top.CreateSelection(); } catch { }
                return curves;
            }
            catch
            {
                MonuCadDraw.DeleteAll(made);
                throw;
            }
        }

        /// <summary>One outline as a sub-path moved by (dx, dy). A closed outline ends with Close and no straight side
        /// back to its start (CorelDRAW draws that side). False when there is nothing to draw.</summary>
        internal static bool Append(ShapesPath path, Sf.Sub sp, double dx, double dy)
        {
            if (sp == null || sp.Segs.Count == 0) return false;
            path.MoveTo(sp.Start.X + dx, sp.Start.Y + dy);
            for (int i = 0; i < sp.Segs.Count; i++)
            {
                var s = sp.Segs[i];
                bool closing = sp.Closed && i == sp.Segs.Count - 1 && !s.Curve;
                if (closing) continue;
                if (s.Curve) path.CurveTo(s.C1.X + dx, s.C1.Y + dy, s.C2.X + dx, s.C2.Y + dy, s.To.X + dx, s.To.Y + dy);
                else path.LineTo(s.To.X + dx, s.To.Y + dy);
            }
            if (sp.Closed) path.Close();
            return true;
        }

        // ------------------------------------------------------------------ the message

        private static string Message(Sf.SignDrawing dr, string name, bool onPiece)
        {
            var parts = new List<string>();
            var b = dr.Bounds;
            int n = dr.Outlines.Count, open = dr.OpenCount;
            parts.Add("The " + Kind(dr.Kind) + " " + name + " came in as one shape, " + Size(b[2] - b[0]) + " × " + Size(b[3] - b[1]) + " in, "
                + (onPiece ? "on the middle of the selected piece" : "on the middle of the page") + ": "
                + n + (n == 1 ? " outline" : " outlines") + (open > 0 ? ", " + open + " of them open" : "") + ".");
            if (open > 0)
                parts.Add("Open outlines are left open: close " + (open == 1 ? "it" : "them") + " before cutting.");
            foreach (var w in dr.Notes) { var line = Plain(w); if (line != null) parts.Add(line); }
            parts.Add("Nothing was marked as a granite piece or an emblem: use Mark as granite piece or Mark as emblem where it fits.");
            return string.Join("\n\n", parts);
        }

        private static string Kind(string k) => k switch
        {
            "Flexi" => "Flexi document",
            "EPS" => "EPS file",
            "Plot file" => "plot file",
            "CASmate" => "CASmate file",
            _ => "file"
        };

        private static string Size(double v) => Math.Round(v, 2).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>A reader's note in plain words, as a sentence.</summary>
        internal static string Plain(string w)
        {
            w = (w ?? "").Trim();
            if (w.Length == 0) return null;
            return char.ToUpperInvariant(w[0]) + w.Substring(1) + (w.EndsWith(".") ? "" : ".");
        }
    }
}
