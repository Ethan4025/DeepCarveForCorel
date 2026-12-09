using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Corel.Interop.VGCore;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Proofs
{
    public sealed partial class ProofService
    {
        /// <summary>One file an export pass writes: dir\Name.Format. An optional one that fails is logged and skipped.</summary>
        private sealed class ExportTarget
        {
            public readonly string Name, Format;
            public readonly bool Optional;
            public ExportTarget(string name, string format, bool optional = false) { Name = name; Format = format; Optional = optional; }
        }

        /// <summary>
        /// Writes the captured artwork to dir\name.format for <paramref name="main"/> and each of <paramref name="extra"/>,
        /// and returns the main file's path. Exports only the artwork that was shown on the confirm screen, from the
        /// document it came from; if that is no longer possible it stops rather than fall back to some other selection.
        /// A proof info bar shown as a preview is never exported. With <paramref name="info"/>, the frame and info bar
        /// are drawn once around the artwork for all the files and taken away again afterwards; that step is then undone
        /// so the drawing, its undo list and its saved state are left as they were. With <paramref name="plot"/>, shapes
        /// tagged to stay off plots (the live words kept inside an outline letter) are left out, also inside groups.
        /// None of this counts as design time.
        /// </summary>
        private string ExportCaptured(string dir, ExportTarget main, ExportTarget[] extra, ProofInfo info, bool plot)
        {
            if (_pickedFile != null) return CopyPicked(dir, main.Name, main.Format);
            using (Orders.OrderTimer.NotTimed())
            {
                var app = App();
                if (_captured == null || _capturedDoc == null)
                    throw new InvalidOperationException("Select the artwork on the page and start again.");
                Document doc;
                ShapeRange sel;
                try
                {
                    doc = _capturedDoc;
                    doc.Activate();
                    int expected = _captured.Count;            // throws when the shapes or the document are gone
                    _captured.CreateSelection();
                    sel = doc.SelectionRange;
                    if (expected == 0 || sel == null || sel.Count != expected)
                        throw new InvalidOperationException("selection mismatch");
                }
                catch (Exception ex)
                {
                    Log.Write("proof: captured artwork is no longer available: " + ex.Message);
                    _captured = null; _capturedDoc = null;
                    throw new InvalidOperationException(
                        "The artwork shown in the preview has changed or its document was closed. Select it on the page and start again.");
                }

                // A proof info bar preview selected with the artwork is left out (of proofs and plot files alike).
                var art = sel;
                var withoutBar = app.CreateShapeRange();
                foreach (Shape s in sel) if (!ProofInfoBar.IsInfoBar(s)) withoutBar.Add(s);
                if (withoutBar.Count == 0)
                    throw new InvalidOperationException("Only the proof info bar is selected. Select the artwork itself and start again.");
                if (withoutBar.Count != sel.Count)
                {
                    art = withoutBar;
                    art.CreateSelection();
                    sel = doc.SelectionRange;
                }

                // Plot files: the parts that stay off plots are left out, also when they sit inside a group (the
                // group's other parts are selected one by one instead), so the cutter never gets a letter edge twice.
                if (plot)
                {
                    ShapeRange parts = null;
                    bool changed = false;
                    try
                    {
                        parts = app.CreateShapeRange();
                        foreach (Shape s in art) changed |= AddPlotParts(s, parts, 0);
                    }
                    catch (Exception ex) { changed = false; Log.Write("plot: parts left off plots not checked: " + ex.Message); }
                    if (changed)
                    {
                        if (parts.Count == 0)
                            throw new InvalidOperationException("Everything selected is marked to stay off plot files. Select the artwork to plot and start again.");
                        parts.CreateSelection();
                        sel = doc.SelectionRange;
                    }
                }

                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, main.Name + "." + main.Format);

                // The proof info bar: drawn for this export only, as one undo step that ends with it gone again.
                Shape bar = null;
                bool grouped = false;
                bool dirty = true;
                try { dirty = doc.Dirty; } catch { }
                var unit = doc.Unit;
                List<Layer> relock = null;
                if (info != null)
                {
                    try
                    {
                        relock = ProofInfoBar.UnlockLayers(doc);      // a preview's locked layer
                        doc.BeginCommandGroup("Proof info bar");
                        grouped = true;
                        doc.Unit = cdrUnit.cdrInch;
                        bar = ProofInfoBar.Draw(app, doc, art, info);
                        art.CreateSelection();
                        if (bar != null) bar.AddToSelection();
                        sel = doc.SelectionRange;
                    }
                    catch (Exception ex)
                    {
                        Log.Write("proof: info bar not drawn, proof saved without it: " + ex.Message);
                        if (bar != null) ProofInfoBar.RemoveBar(bar);
                        bar = null;
                        try { art.CreateSelection(); sel = doc.SelectionRange; } catch { }
                    }
                }

                bool drawn = bar != null;
                try
                {
                    ExportOne(app, doc, sel, dir, main);
                    foreach (var t in extra ?? new ExportTarget[0])
                    {
                        try { ExportOne(app, doc, sel, dir, t); }
                        catch (Exception ex) when (t.Optional) { Log.Write("proof: " + t.Name + "." + t.Format + " not made: " + ex.Message); }
                    }
                }
                finally
                {
                    if (bar != null) ProofInfoBar.RemoveBar(bar);
                    if (grouped)
                    {
                        try { doc.Unit = unit; } catch { }
                        bool ended = false;
                        try { doc.EndCommandGroup(); ended = true; } catch { }
                        // The step drew the bar and took it away again: undo it so it leaves no empty entry in the
                        // undo list. Only when something was drawn, so the designer's own last step is never undone.
                        if (ended && drawn)
                        {
                            try { doc.Undo(1); } catch (Exception ex) { Log.Write("proof: info bar step not undone: " + ex.Message); }
                        }
                        ProofInfoBar.Relock(relock);
                        try { if (!dirty) doc.Dirty = false; } catch { }
                        try { art.CreateSelection(); } catch { }
                        try { app.ActiveWindow?.Refresh(); } catch { }
                    }
                    else if (plot)
                    {
                        try { art.CreateSelection(); } catch { }
                    }
                }
                return file;
            }
        }

        /// <summary>Adds <paramref name="s"/> to <paramref name="parts"/>, or, when it is a group holding parts that stay
        /// off plots, its other parts one by one. Returns true when something was left out.</summary>
        private static bool AddPlotParts(Shape s, ShapeRange parts, int depth)
        {
            if (OffPlots(s)) return true;
            bool isGroup = false;
            try { isGroup = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (!isGroup || depth > 20 || !HoldsOffPlotPart(s, depth)) { parts.Add(s); return false; }
            foreach (Shape child in s.Shapes) AddPlotParts(child, parts, depth + 1);
            return true;
        }

        private static bool HoldsOffPlotPart(Shape group, int depth)
        {
            if (depth > 20) return false;
            try
            {
                foreach (Shape c in group.Shapes)
                {
                    if (OffPlots(c)) return true;
                    if (c.Type == cdrShapeType.cdrGroupShape && HoldsOffPlotPart(c, depth + 1)) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>Tagged to stay off plots (DeepCarvePlot = "omit"), or the live words inside an outline letter.</summary>
        private static bool OffPlots(Shape s)
        {
            try
            {
                if (Tools.PlotDraw.Omitted(s)) return true;
                return Tools.ToolKit.GetTag(s, Tools.EngravingTypes.PartTag) == "letters";
            }
            catch { return false; }
        }

        /// <summary>Exports the current selection to dir\name.format (written beside the target first; an earlier file
        /// with the same name is only replaced once the new one exists).</summary>
        private static void ExportOne(Application app, Document doc, ShapeRange sel, string dir, ExportTarget target)
        {
            var format = target.Format;
            var file = Path.Combine(dir, target.Name + "." + format);
            var tmp = Path.Combine(dir, target.Name + ".tmp-" + Guid.NewGuid().ToString("N") + "." + format);
            try
            {
                double w = app.ConvertUnits(sel.SizeWidth, doc.Unit, cdrUnit.cdrInch);
                double h = app.ConvertUnits(sel.SizeHeight, doc.Unit, cdrUnit.cdrInch);
                if (format == "pdf")
                {
                    var settings = doc.PDFSettings;
                    var before = settings.PublishRange;
                    var curvesBefore = settings.TextAsCurves;
                    settings.PublishRange = pdfExportRange.pdfSelection;
                    settings.TextAsCurves = true;       // PDFs carry outlines: only the plot SVG keeps live fonts
                    try { doc.PublishToPDF(tmp); }
                    finally { settings.PublishRange = before; settings.TextAsCurves = curvesBefore; }
                }
                else if (format == "png" || format == "jpg")
                {
                    ExportBitmap(doc, tmp, format == "png" ? cdrFilter.cdrPNG : cdrFilter.cdrJPEG,
                                 DpiFor(w, h, ExportDpi, ExportMaxPixels), format == "png");
                }
                else
                {
                    // Vector formats keep the artwork as outlines (needed for plotting).
                    cdrFilter filter = format == "svg" ? cdrFilter.cdrSVG
                                     : format == "dxf" ? cdrFilter.cdrDXF
                                     : format == "plt" ? cdrFilter.cdrPLT
                                     : cdrFilter.cdrEPS;
                    doc.Export(tmp, filter, cdrExportRange.cdrSelection, null, null);
                }
                if (!File.Exists(tmp) || new FileInfo(tmp).Length == 0)
                    throw new InvalidOperationException("CorelDRAW did not write the file.");
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            finally { TryDelete(tmp); }
        }
    }
}
