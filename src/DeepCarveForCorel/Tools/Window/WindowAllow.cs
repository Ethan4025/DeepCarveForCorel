using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The fixed list of what the DeepCarve window may do (build plan 4.3): tool ids it may run, Tools-docker panel actions
    /// it may call, and the fields it may set. Anything else is refused. The self-test checks the run ids still exist.
    /// </summary>
    internal static class WindowAllow
    {
        /// <summary>Tools the window runs by id (ToolCatalog.Run keeps the undo name, subscription check and log).</summary>
        public static readonly string[] RunIds =
        {
            "plot.proof", "plot.area", "fills.to-grey", "fills.restore", "shapes.pieces-joints", "shapes.iso-view",
            "panels.split-lines", "panels.space-across", "panels.space-down", "panels.spread", "lettering.check",
            "panels.fit", "lines.width", "lines.open-select", "lines.outline-to-shape", "lines.duplicates",
            "lines.reduce", "arrange.mirror", "lines.contour",
            // emblem plan 5.2 / 11.6, round 2 (2026-12-09): the window offers Compound and Uncompound (owner, revision 4)
            "emblems.compound", "emblems.uncompound",
        };

        /// <summary>Tools-docker panel actions the window may call, by panel (each changes the drawing).</summary>
        public static readonly Dictionary<string, string[]> PanelActions = new Dictionary<string, string[]>
        {
            ["fills"] = new[] { "apply", "finish", "paint", "unpaint", "grey", "restore" },
            // round 6 (2026-12-09, emblem plan 11.7): "rebuild" = Rebuild panel with the Panel tab's values on the selected
            // panel (never the saved options); "save" = Save as shop standard (the only window path that changes them)
            ["panels"] = new[] { "build", "space", "spread", "rebuild", "save" },
        };

        /// <summary>The fields the window's "set" may change. Each is one undo step named "DeepCarve: &lt;label&gt;".</summary>
        public static readonly Dictionary<string, string> SetFields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // size and position (every view with an object)
            ["size.w"] = "Width", ["size.h"] = "Height", ["size.x"] = "X", ["size.y"] = "Y", ["size.rot"] = "Rotate",
            ["size.flipH"] = "Flip horizontal", ["size.flipV"] = "Flip vertical",
            // nothing selected: the page
            ["page.preset"] = "Page size", ["page.fit"] = "Fit page to artwork",["page.w"] = "Page width", ["page.h"] = "Page height", ["page.orient"] = "Orientation",
            // granite piece
            ["piece.type"] = "Piece type", ["piece.thickness"] = "Thickness", ["piece.snap"] = "Snap together",
            // text and lettering
            ["text.font"] = "Font", ["text.style"] = "Style", ["text.letterSize"] = "Letter Size", ["text.widthPct"] = "Width",
            ["text.slant"] = "Slant", ["text.fontSet"] = "Font set", ["text.cut"] = "Engraving type",
            ["text.charSpacing"] = "Letter space", ["text.kerning"] = "Kerning", ["text.lineSpacing"] = "Line spacing",
            ["text.baseline"] = "Baseline shift", ["text.align"] = "Align", ["text.role"] = "Lettering role",
            ["text.raisedGranite"] = "Letters show the stone's granite",
            ["text.gapAcross"] = "Horizontal gap", ["text.gapDown"] = "Vertical gap",
            // panel
            ["panel.kind"] = "Panel kind", ["panel.marginEnds"] = "Margin: ends", ["panel.marginTopBottom"] = "Margin: top and bottom",
            ["panel.sectionFinish"] = "Finish",
            // round 6 (2026-12-09; emblem plan 9.5 / 11.7): the Rebuild block sends all its values at once (value: an object).
            // The old Panel lines fields (panel.lineStyle, lineWidth, corners, scallop) changed the shop's saved options
            // instead of the selected panel (plan 9.5); they are gone
            ["panel.rebuild"] = "Rebuild panel",
            // lines and shapes
            ["lines.strokeWidth"] = "Stroke width", ["lines.strokeColor"] = "Stroke color", ["lines.nodeType"] = "Node type",
            ["lines.segment"] = "Segment", ["lines.join"] = "Join", ["lines.break"] = "Break",
            ["lines.tolerance"] = "Extra node allowance",
            ["contour.size"] = "Contour", ["contour.holes"] = "Include holes", ["contour.corner"] = "Corners", ["contour.keep"] = "Keep the original",
            // emblems (round 2, 2026-12-09): value "old" = Take back its old paint, "keep" = Keep the compounded paint (owner Q10-1)
            ["emblem.uncompound"] = "Uncompound emblems",
            // emblems round 5 (2026-12-09; plan 9.9 / 11.6): the whole emblem painted (owner, section 10), the finish inside
            // in the stone's own granite (owner, revision 4), Refit and Match the stone
            ["emblem.paint"] = "Paint", ["emblem.finish"] = "Finish inside", ["emblem.refit"] = "Refit", ["emblem.match"] = "Match the stone",
        };

        /// <summary>Fields that only change a remembered value (no undo step, no drawing change).</summary>
        public static readonly string[] RememberOnly =
        {
            "text.gapAcross", "text.gapDown", "panel.marginEnds", "panel.marginTopBottom", "piece.snap", "lines.tolerance", "contour.size", "contour.holes", "contour.corner", "contour.keep",
        };

        /// <summary>
        /// Remembered choices that can be changed with a shape on a locked layer picked (owner, Q6, 2026-12-06). They
        /// change a remembered value only, never the drawing. The host also skips its open-drawing check for them (the
        /// page shows no tabs with no drawing open, so that case is not reached today). The page has the same list by
        /// its own names (ui\window\window.js ANYTIME).
        /// </summary>
        public static readonly string[] AnyTime =
        {
            "contour.size", "contour.holes", "contour.corner", "contour.keep", "text.gapAcross", "text.gapDown",
            "panel.marginEnds", "panel.marginTopBottom", "piece.snap",
        };

        /// <summary>
        /// The any-time choices remembered on this PC only: these alone may also change while DeepCarve is Locked (no
        /// subscription). The panel margins and Snap together are whole-shop settings, so they still need the
        /// subscription, as on the Settings docker. The page has the same list (ui\window\window.js THISPC).
        /// </summary>
        public static readonly string[] ThisPcOnly =
        {
            "contour.size", "contour.holes", "contour.corner", "contour.keep", "text.gapAcross", "text.gapDown",
        };

        public static bool IsAnyTime(string field) => field != null && AnyTime.Contains(field);

        public static bool IsThisPcOnly(string field) => field != null && ThisPcOnly.Contains(field);

        /// <summary>Only the listed ids run (old hidden ids and the fills.finish-* ids are not on the list).</summary>
        public static bool IsRun(string id) => id != null && RunIds.Contains(id);

        public static bool IsPanelAction(string panel, string action) =>
            panel != null && action != null && PanelActions.TryGetValue(panel, out var list) && list.Contains(action);

        public static bool IsSetField(string field) => field != null && SetFields.ContainsKey(field);

        public static string Label(string field) => field != null && SetFields.TryGetValue(field, out var l) ? l : field;
    }
}
