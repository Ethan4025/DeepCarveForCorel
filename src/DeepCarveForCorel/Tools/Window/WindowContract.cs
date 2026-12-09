using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The names the DeepCarve window's page uses (ui\window\views\*.js) matched to the host's own (WindowAllow). The page
    /// was built from the round-5 mockup and names its boxes after what they show ("stroke.width", "panel.lines.hard",
    /// "nodes.type"); the host keeps one name per change. Pure: the self-test checks every page name has a host field.
    /// </summary>
    internal static class WindowContract
    {
        /// <summary>Page field -> host field (WindowAllow.SetFields). Names that are the same on both sides are not listed.</summary>
        public static readonly Dictionary<string, string> FieldAliases = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["piece.width"] = "size.w",
            ["piece.height"] = "size.h",
            ["stroke.width"] = "lines.strokeWidth",
            ["stroke.color"] = "lines.strokeColor",
            ["nodes.type"] = "lines.nodeType",
            ["nodes.edit"] = "lines.segment",
            ["reduce.tolerance"] = "lines.tolerance",
            ["gaps.across"] = "text.gapAcross",
            ["gaps.down"] = "text.gapDown",
            ["panel.margin.ends"] = "panel.marginEnds",
            ["panel.margin.topBottom"] = "panel.marginTopBottom",
            ["panel.lines.type"] = "panel.lineStyle",
            ["panel.lines.hard"] = "panel.lineWidth",
            ["panel.lines.scallop"] = "panel.scallop",
            ["panel.lines.radius"] = "panel.corners",
        };

        /// <summary>Every field name the page sends today: the self-test checks each has a host field, and tools\check-build.ps1 (page step) checks ui\window\views\*.js sends exactly these.</summary>
        public static readonly string[] PageFields =
        {
            "size.w", "size.h", "size.x", "size.y", "size.rot", "size.flip",
            "page.preset", "page.fit", "page.w", "page.h", "page.orient",
            "piece.width", "piece.height", "piece.thickness", "piece.type", "piece.snap",
            "text.font", "text.style", "text.letterSize", "text.widthPct", "text.slant", "text.fontSet", "text.cut",
            "text.raisedGranite", "text.charSpacing", "text.kerning", "text.lineSpacing", "text.baseline",
            "text.align", "text.role", "gaps.across", "gaps.down",
            "panel.kind", "panel.margin.ends", "panel.margin.topBottom", "panel.lines.type", "panel.lines.hard",
            "panel.lines.scallop", "panel.lines.radius", "panel.sectionFinish",
            "stroke.width", "stroke.color", "contour.size", "contour.holes", "contour.keep", "contour.corner",
            "nodes.type", "nodes.edit", "reduce.tolerance",
            "emblem.uncompound", "emblem.paint", "emblem.finish", "emblem.refit", "emblem.match",
        };

        /// <summary>The host field for a page field ("size.flip" with "h"/"v" becomes size.flipH / size.flipV).</summary>
        public static string Field(string pageField, object value)
        {
            if (pageField == null) return null;
            if (pageField == "size.flip")
            {
                var v = (Convert.ToString(value, CultureInfo.InvariantCulture) ?? "").Trim().ToLowerInvariant();
                return v == "v" || v == "vertical" ? "size.flipV" : "size.flipH";
            }
            return FieldAliases.TryGetValue(pageField, out var f) ? f : pageField;
        }

        /// <summary>Fields the page sends whose keep-proportions lock is always off (a piece's own Width and Height boxes).</summary>
        public static bool NeverKeep(string pageField) => pageField == "piece.width" || pageField == "piece.height";

        /// <summary>Remembered keys: the page's name -> the host's (WindowPanel.Remember).</summary>
        public static string RememberKey(string key)
        {
            switch (key)
            {
                case "panel-lock": return "panelLock";
                case "open-groups": return "openGroups";
                default: return key;
            }
        }

        // ------------------------------------------------------------------ panel line styles (PanelsOptions.Type)

        /// <summary>PanelsOptions.Type values and the words the Panels tab and the window show for them.</summary>
        public static readonly (string Type, string Label)[] PanelStyles =
        {
            ("frost", "Steeled panel only"), ("single", "Single line"), ("single-frost", "Single line and steeled band"), ("double", "Double line"),
        };

        public static string PanelStyleLabel(string type) =>
            PanelStyles.FirstOrDefault(p => p.Type.Equals(type ?? "", StringComparison.OrdinalIgnoreCase)).Label ?? PanelStyles[1].Label;

        /// <summary>The PanelsOptions.Type for a word (or a type itself), or null when unknown.</summary>
        public static string PanelStyleType(string labelOrType)
        {
            var t = (labelOrType ?? "").Trim();
            foreach (var p in PanelStyles)
                if (p.Label.Equals(t, StringComparison.OrdinalIgnoreCase) || p.Type.Equals(t, StringComparison.OrdinalIgnoreCase)) return p.Type;
            return null;
        }

        // ------------------------------------------------------------------ words the page shows

        /// <summary>"the lettering fills 82% of the width" for the Proportions ? (null when not known).</summary>
        public static string FillWords(double? widthPct, double? heightPct)
        {
            if (widthPct == null) return null;
            var s = "the lettering fills " + Math.Round(widthPct.Value).ToString(CultureInfo.InvariantCulture) + "% of the width";
            if (heightPct != null) s += " and " + Math.Round(heightPct.Value).ToString(CultureInfo.InvariantCulture) + "% of the height";
            return s;
        }

        /// <summary>"Smallest size for V sunk: 0.75 in".</summary>
        public static string SmallestTitle(string cut, double min) =>
            min <= 0 ? null : "Smallest size for " + (string.IsNullOrWhiteSpace(cut) ? "this cut" : cut) + ": " + WindowUnits.Format(min, WindowUnits.Inch) + " in";

        /// <summary>The Role tab's letter count as the page reads it: {family:{n, limit}, names:{...}, epitaph:{...}}.</summary>
        public static Dictionary<string, object> CountsForPage(IEnumerable<WindowRoleCount> counts)
        {
            var d = new Dictionary<string, object>();
            foreach (var c in counts ?? Enumerable.Empty<WindowRoleCount>())
                d[c.role] = new Dictionary<string, object> { ["n"] = c.letters, ["limit"] = c.limit, ["word"] = c.word, ["cls"] = c.cls };
            return d;
        }

        // ------------------------------------------------------------------ the selection key (stale guard)

        /// <summary>
        /// A key for "what is selected": the drawing and the selected shapes' ids, in order. Two views with the same key show
        /// the same shapes, so an edit typed for the older one may still land (only the values changed, e.g. by the window's
        /// own change); a different key means the selection moved and the edit is refused.
        /// </summary>
        public static string SelectionKey(string kind, string doc, IEnumerable<int> ids)
        {
            var list = (ids ?? Enumerable.Empty<int>()).ToList();
            if (list.Count > 50) list = list.Take(25).Concat(new[] { -list.Count }).Concat(list.Skip(list.Count - 25)).ToList();
            return (kind ?? "") + "|" + (doc ?? "") + "|" + string.Join(",", list.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
