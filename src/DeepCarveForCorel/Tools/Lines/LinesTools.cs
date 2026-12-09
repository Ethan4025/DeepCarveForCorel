using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using static DeepCarve.Corel.Tools.LinesGeometry;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Lines drop-down: stroke widths, Contour, stencil strokes, strokes into shapes, finding open and stacked shapes,
    /// and cleaning up DXF imports. Gray design from outlines and Make cuttable are listed here but sit in the Plot menu
    /// (section Ready to cut, toolbar round 2, 2026-12-06; their ids keep "lines."). The bigger tools live in their own
    /// Lines*.cs files; the small ones are here.
    /// </summary>
    internal static class LinesTools
    {
        private const string G = "Lines";

        internal static IEnumerable<ToolDef> Tools()
        {
            // Width
            yield return new ToolDef
            {
                Id = "lines.width", Group = G, Section = "Width", Caption = "Set stroke width",
                Tip = "Sets the stroke (outline) of every selected shape to the saved width (0.01 in to start with; change it in Settings).",
                Keys = "Hold Ctrl to type a new width first.", Run = Width
            };
            yield return new ToolDef
            {
                Id = "lines.stencil", Group = G, Section = "Width", Caption = "Match stencil stroke width",
                Tip = "Draw a straight line across ONE stroke and select it, then Shift-click the artwork. The artwork is made thicker or thinner so its strokes match the saved width (0.08 in to start with; change it in Settings), then turned into the gray design.",
                Keys = "Hold Ctrl to type a new stroke width first.", Run = LinesStencil.Run
            };
            // Contour replaced Bolder and Thinner (owner, 2026-12-06). Their hidden ids were removed (T1); the setting key
            // lines.bolder stays as the Contour size.
            yield return new ToolDef
            {
                Id = "lines.contour", Group = G, Section = "Width", Caption = "Contour",
                Tip = "Grows or shrinks the selected shapes by one size: a minus sign shrinks them inward, a plain number grows them outward. " +
                      "Include holes: on, every outline of the shape is done, the outside and its holes (a P gets the outside and the hole); off, only the outermost outline. " +
                      "Corners: Square, Round or Bevel. It starts with the last size and corners used. Text becomes curves.",
                Keys = "Hold Ctrl to use the last size, holes and corners without asking.", Run = Contour
            };

            // Gray design from outlines and Make cuttable: Plot menu, Ready to cut (owner, round 2)
            yield return new ToolDef
            {
                Id = "lines.shop-grey", Group = "Plot", Section = "Ready to cut", Caption = "Gray design from outlines",
                Tip = "Turns a selected outline drawing (for example a DXF file from a CAD program) into the shop's gray design: black pieces, the Steeled shade inside the letters, black text on top.",
                Keys = "Hold Shift for a cutting outline instead (thin black outline, no fill), the same as Plot > Cutting outline.", Run = ShopGray
            };

            yield return new ToolDef
            {
                Id = "lines.vectorize", Group = "Plot", Section = "Ready to cut", Caption = "Make cuttable",
                Tip = "Turns a picture (bitmap), brush strokes (CorelDRAW's Artistic Media) and thick outlines into solid shapes the cutter can follow: traces, welds, removes tiny bits, removes extra nodes and applies the gray design. " +
                      "Effects on the selection (shadows, bevels, lenses, see-through, blends, contours, envelopes) are flattened first; text stays text.",
                Keys = "Hold Ctrl to keep the original picture.", Run = LinesVectorize.Run
            };
            yield return new ToolDef
            {
                Id = "lines.outline-to-shape", Group = G, Section = "Strokes and nodes", Caption = "Stroke to Shape",
                Tip = "Turns the selected strokes (outlines) into filled shapes. A shape's own fill is kept as a separate object under its new outline shape.",
                Run = OutlineToShape
            };
            yield return new ToolDef
            {
                Id = "lines.reduce", Group = G, Section = "Strokes and nodes", Caption = "Remove extra nodes",
                Tip = "Removes the points (nodes) the selected curves don't need, so they cut smoothly. Curves move no more than the saved amount (0.003 in to start with; change it in Settings).",
                Keys = "Hold Ctrl to type a new amount first.", Run = Reduce
            };
            yield return new ToolDef
            {
                Id = "lines.media", Group = G, Section = "Strokes and nodes", Caption = "Break up brush strokes",
                Tip = "Breaks strokes drawn with CorelDRAW's Artistic Media (brush) tool into plain shapes and removes the lines they were drawn along.",
                Run = ReleaseMedia
            };

            // Check
            yield return new ToolDef
            {
                Id = "lines.open-mark", Group = G, Section = "Check", Caption = "Mark open lines",
                Tip = "Puts a red copy, with arrowheads at its ends, of every unclosed line in the selection (or on the page) on a layer \"Open shapes\". The artwork itself is not changed.",
                Run = LinesCheck.MarkOpen
            };
            yield return new ToolDef
            {
                Id = "lines.open-select", Group = G, Section = "Check", Caption = "Select open lines",
                Tip = "Selects the unclosed lines and curves in the selection (or on the page when nothing is selected).",
                Run = LinesCheck.SelectOpen
            };
            yield return new ToolDef
            {
                Id = "lines.duplicates", Group = G, Section = "Check", Caption = "Remove stacked duplicates",
                Tip = "Deletes pieces lying exactly on top of an identical piece and marks the pieces that still overlap in blue on a layer \"Overlaps\". Groups and fills are kept.",
                Keys = "Hold Ctrl for a slower, piece-by-piece check that also finds lines drawn twice.", Run = LinesCheck.Duplicates
            };

            // Clean up
            yield return new ToolDef
            {
                Id = "lines.small", Group = G, Section = "Clean up", Caption = "Delete small pieces",
                Tip = "Finds the pieces smaller than the saved size (0.1 in to start with; change it in Settings) in both width and height, selects them and asks before deleting. Text is never deleted.",
                Keys = "Hold Ctrl to type a new size first.", Run = LinesCleanup.SmallPieces
            };
            yield return new ToolDef
            {
                Id = "lines.dxf", Group = G, Section = "Clean up", Caption = "Repair DXF import",
                Tip = "For a drawing brought in from a CAD program (DXF file), on this page: merges the layers into one, joins the lines into closed shapes and applies the gray design.",
                Run = LinesCleanup.RepairDxf
            };
            // (Knock out lettering, lines.knockout, was removed in toolbar round 2, owner 2026-12-06)
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return Setting("lines.width", "Stroke width", "The width Set stroke width gives the selected strokes (outlines).", 0.01, 0.0005, 1);
            yield return Setting("lines.stencil", "Stencil stroke width", "The stroke width Match stencil stroke width gives the artwork.", 0.08, 0.005, 2);
            // the key keeps its first name (lines.bolder) so a saved shop value still counts
            yield return Setting("lines.bolder", "Contour size", "The size Contour starts with until it has been used once; after that it starts with the last size used.", 0.015, 0.001, 0.5);
            yield return Setting("lines.small", "Small piece size", "Delete small pieces finds pieces smaller than this in both width and height.", 0.1, 0.001, 12);
            yield return Setting("lines.vectorize-min", "Thickest line kept as a line", "Make cuttable turns outlines this wide or wider into shapes.", 0.06, 0.001, 2);
            yield return Setting("lines.cleanup", "Tiny bits removed", "Make cuttable removes bits smaller than this in both width and height.", 0.09, 0, 12);
            yield return Setting("lines.reduce", "Extra node allowance", "How far Remove extra nodes and Make cuttable may move a curve.", 0.003, 0.0001, 0.1);
        }

        private static SettingDef Setting(string key, string label, string help, double def, double min, double max) =>
            new SettingDef { Key = key, Group = G, Label = label, Help = help, Unit = "in", Default = def, Min = min, Max = max };

        /// <summary>
        /// With Ctrl held, asks for a new value of the preset and saves it. False when the person cancelled
        /// (the tool then stops quietly). The dialog only accepts a number in the preset's range, so an
        /// empty or wrong value is never saved.
        /// </summary>
        internal static bool Preset(ToolArgs a, string key, string title, string prompt)
        {
            if (!a.Ctrl) return true;
            var def = ToolCatalog.Setting(key);
            var v = ToolDialogs.AskNumber(title, prompt, ToolSettings.Number(key), "in", def?.Min ?? 0, def?.Max ?? 1000);
            if (v == null) return false;
            ToolSettings.SetNumber(key, v.Value);
            Log.Write("tools: " + key + " set to " + ToolDialogs.Num(v.Value));
            return true;
        }

        internal static string In(double v) => ToolDialogs.Num(v) + " in";

        // ------------------------------------------------------------------ Stroke width

        private static void Width(ToolArgs a)
        {
            if (!Preset(a, "lines.width", "Set stroke width", "Width for the selected strokes:")) return;
            var w = ToolSettings.Number("lines.width");
            var sel = ToolKit.Selection(1, "Select the shapes whose stroke you want to change.");
            ToolKit.Run("Stroke width", d =>
            {
                var shapes = Leaves(sel).Where(s => { try { return s.CanHaveOutline; } catch { return false; } }).ToList();
                var lined = shapes.Where(s => OutlineWidth(s) > 0).ToList();
                if (lined.Count > 0)
                    foreach (var s in lined) s.Outline.Width = w;
                else    // nothing had an outline: give them one, as asked
                    foreach (var s in shapes) s.Outline.SetProperties(w, Color: ToolKit.Gray(Black));
                Log.Write("tools: lines.width " + In(w) + " on " + (lined.Count > 0 ? lined.Count : shapes.Count));
            });
        }

        // ------------------------------------------------------------------ Contour (was Bolder / Thinner)

        // remembered on this PC (never in a shop setup): the last size (a minus sign = inward), holes, corners
        internal const string ContourLastKey = "lines.contour-last";
        internal const string ContourHolesKey = "lines.contour-holes";
        internal const string ContourCornerKey = "lines.contour-corner";
        private static readonly string[] Corners = { "Square", "Round", "Bevel" };

        // a minus sign shrinks inward, a plain number grows outward
        private static void Contour(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the lettering or artwork to contour.");
            var max = ToolCatalog.Setting("lines.bolder")?.Max ?? 0.5;
            // starts with the last size used, else the shop's Contour size; the last corners, else Square
            double size = ToolSettings.Number(ContourLastKey, double.NaN);
            if (double.IsNaN(size) || size == 0 || Math.Abs(size) > max) size = ToolSettings.Number("lines.bolder");
            bool holes = ToolSettings.Flag(ContourHolesKey, true);
            int corner = Math.Max(0, Array.IndexOf(Corners, ToolSettings.Text(ContourCornerKey, Corners[0])));
            if (!a.Ctrl)
            {
                var r = ToolDialogs.Form("Contour", "Grows or shrinks the selected shapes. A minus sign shrinks them inward (-0.015); a plain number grows them outward (0.015).",
                    new FormField { Key = "size", Label = "Contour size", Kind = "length", Value = size, Min = -max, Max = max },
                    new FormField { Key = "holes", Label = "Include holes (a P gets the outside and the hole)", Kind = "check", Value = holes },
                    new FormField { Key = "corner", Label = "Corners", Kind = "choice", Options = Corners, Value = corner });
                if (r == null) return;
                size = Convert.ToDouble(r["size"], CultureInfo.InvariantCulture);
                holes = r["holes"] is bool h && h;
                corner = Math.Min(Corners.Length - 1, Math.Max(0, Convert.ToInt32(r["corner"], CultureInfo.InvariantCulture)));
                if (size == 0) throw new ToolStop("Type a size other than 0: a plain number grows the shapes, a minus sign shrinks them.");
                ToolSettings.RememberNumber(ContourLastKey, size);
                ToolSettings.RememberFlag(ContourHolesKey, holes);
                ToolSettings.RememberText(ContourCornerKey, Corners[corner]);
            }
            bool inward = size < 0;
            double by = Math.Abs(size);
            // the same rules as the DeepCarve window's Contour (LinesGeometry.ContourAll)
            var n = ToolKit.Run("Contour", d => ContourAll(sel, by, !inward, Corners[corner], holes, keep: false));
            int done = n.Done, kept = n.Kept;
            Log.Write("tools: lines.contour " + (inward ? "-" : "+") + In(by) + (holes ? " holes" : " outside only") + " " + Corners[corner] + " on " + done + ", kept " + kept);
            if (done == 0 && kept == 0) throw new ToolStop(ContourNothing(n));
            if (kept > 0)
                ToolDialogs.Info("Contour", kept + (kept == 1 ? " piece" : " pieces") + " could not be "
                    + (inward ? "shrunk (too thin)" : "grown") + " by " + In(by) + " and " + (kept == 1 ? "was" : "were") + " left as before.");
        }

        // ------------------------------------------------------------------ Grayscale from outlines

        private static void ShopGray(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the outline panel (for example a DXF import) first.");
            if (a.Shift)
            {
                ToolKit.Run("Cutting outline", d => { foreach (var s in Leaves(sel)) if (!IsBitmap(s)) CuttingOutline(s); });
                return;
            }
            GrayResult res = null;
            ToolKit.Run("Grayscale from outlines", d =>
            {
                var leaves = Leaves(sel);
                try { sel.UngroupAll(); } catch { }
                res = Grayscale(leaves);
                Range(res.Shapes).CreateSelection();
            });
            Log.Write("tools: lines.shop-grey pieces " + res.Pieces + ", counters " + res.Counters + ", open " + res.Open + ", text " + res.Text + ", left " + res.Left);
            if (res.Open > 0 || res.Left > 0)
                ToolDialogs.Info("Gray design from outlines", GrayNote(res));
        }

        /// <summary>The note after a grayscale when something could not be filled.</summary>
        internal static string GrayNote(GrayResult res)
        {
            var lines = new List<string>();
            if (res.Open > 0)
                lines.Add(res.Open + (res.Open == 1 ? " line is" : " lines are") + " not closed, so " + (res.Open == 1 ? "it has" : "they have") + " a thin black outline instead of a fill. \"Mark open lines\" shows where.");
            if (res.Left > 0)
                lines.Add(res.Left + (res.Left == 1 ? " object (a picture, PowerClip or effect) was" : " objects (pictures, PowerClips or effects) were") + " left as before.");
            return string.Join("\n\n", lines);
        }

        // ------------------------------------------------------------------ Stroke to Shape

        private static void OutlineToShape(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the shapes whose outlines you want as shapes.");
            var lined = ToolKit.Look(d => Leaves(sel).Where(s => !IsBitmap(s) && OutlineWidth(s) > 0).ToList());
            if (lined.Count == 0) throw new ToolStop("None of the selected shapes has an outline.");
            var made = new List<Shape>();
            ToolKit.Run("Stroke to Shape", d =>
            {
                foreach (var s in lined)
                {
                    // the fill first, as its own object (so it is never lost)
                    Shape fill = null;
                    if (HasFill(s)) { fill = s.Duplicate(); fill.Outline.SetNoOutline(); }
                    var obj = s.Outline.ConvertToObject();
                    if (obj == null) continue;
                    // the original's fill now lives in `fill` and its outline in `obj`
                    try { if (Alive(s) && s.StaticID != obj.StaticID) s.Delete(); } catch { }
                    if (fill != null) { try { obj.OrderFrontOf(fill); } catch { } }
                    made.Add(obj);
                }
                if (made.Count > 0) Range(made).CreateSelection();
            });
            Log.Write("tools: lines.outline-to-shape " + made.Count);
        }

        // ------------------------------------------------------------------ Reduce nodes

        private static void Reduce(ToolArgs a)
        {
            if (!Preset(a, "lines.reduce", "Remove extra nodes", "How far a curve may move when nodes are removed:")) return;
            var tol = ToolSettings.Number("lines.reduce");
            var sel = ToolKit.Selection(1, "Select the curves to simplify.");
            int before = 0, after = 0, curves = 0;
            ToolKit.Run("Reduce nodes", d => { foreach (var s in Leaves(sel).Where(IsCurve)) { curves++; before += s.Curve.Nodes.Count; after += ReduceNodes(s, tol); } });
            if (curves == 0) throw new ToolStop("Select curves first (text and plain rectangles or ellipses have to be converted to curves).");
            Log.Write("tools: lines.reduce " + In(tol) + " " + before + " -> " + after);
            ToolDialogs.Info("Remove extra nodes", before == after ? "No nodes could be removed within " + In(tol) + "."
                : "Removed " + (before - after) + " of " + before + " nodes.");
        }

        /// <summary>Removes nodes a curve does not need within <paramref name="tol"/> inches. Returns the nodes left.</summary>
        internal static int ReduceNodes(Shape s, double tol)
        {
            try { s.Curve.Nodes.All().AutoReduce(tol); } catch (System.Exception ex) { Log.Write("tools: lines reduce failed: " + ex.Message); }
            return s.Curve.Nodes.Count;
        }

        // ------------------------------------------------------------------ Release artistic media

        private static void ReleaseMedia(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the artistic media strokes first.");
            var media = ToolKit.Look(d => Leaves(sel).Where(IsMedia).ToList());
            if (media.Count == 0) throw new ToolStop("None of the selected objects is an artistic media stroke (a line drawn with the Artistic Media tool).");
            var parts = new List<Shape>();
            ToolKit.Run("Release artistic media", d =>
            {
                foreach (var m in media) parts.AddRange(LinesGeometry.ReleaseMedia(m));
                if (parts.Count > 0) Range(parts).CreateSelection();
            });
            Log.Write("tools: lines.media released " + media.Count);
        }
    }
}
