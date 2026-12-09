using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "Set panel kind…": marks the selected shapes as a family-name panel, a names-and-dates panel or an epitaph panel
    /// (Clear mark takes it off). A marked shape is a panel to the proportion check, Fit panel to names and Swap polish
    /// and frost, and keeps its outline width when it is resized. Unmarked panels the Panels group built are judged by
    /// their lettering: the role the lettering text tools tag it with ("DeepCarveLetterRole": family, names, dates or
    /// epitaph: names or dates make names and dates, else a family name makes family name, an epitaph alone makes an
    /// epitaph panel) first, and only when no lettering has a role, by its lines (one line = family name).
    /// </summary>
    internal static class PanelsKind
    {
        /// <summary>The tag the lettering text tools (Family name, Names and dates, Epitaph) put on the lettering they make.</summary>
        public const string RoleTag = "DeepCarveLetterRole";

        /// <summary>
        /// The panel kind the lettering's roles say. Names or dates (also beside a family name, as on a flat marker with
        /// both) make a names-and-dates panel; else a family name makes a family-name panel; an epitaph alone makes an
        /// epitaph panel (its own kind since 2026-12-04, with its own ranges and Fit margins). Null when no lettering
        /// carries a role (lettering made without the text tools), so the caller falls back to its guess. Never throws.
        /// </summary>
        internal static string FromRoles(IEnumerable<Shape> lettering)
        {
            bool family = false, names = false, epitaph = false;
            foreach (var c in lettering)
            {
                foreach (var r in Roles(c, 0))
                {
                    if (r == "family") family = true;
                    else if (r == "names" || r == "dates") names = true;
                    else if (r == "epitaph") epitaph = true;
                }
                if (names) break;
            }
            return names ? PanelUnit.Names : family ? PanelUnit.Family : epitaph ? PanelUnit.Epitaph : null;
        }

        /// <summary>The role of one piece of lettering ("family", "names", "dates", "epitaph"), or null when it has none.
        /// A group without a role of its own takes the first role found among its parts.</summary>
        internal static string RoleOf(Shape s) => Roles(s, 0).FirstOrDefault();

        // the role on the shape, or for an untagged group the roles of its parts
        private static IEnumerable<string> Roles(Shape s, int depth)
        {
            var list = new List<string>();
            if (s == null) return list;
            string own = null;
            try { own = ToolKit.GetTag(s, RoleTag); } catch { }
            own = own?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(own)) { list.Add(own); return list; }
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (!group || depth > 4) return list;
            try { foreach (Shape c in s.Shapes) list.AddRange(Roles(c, depth + 1)); } catch { }
            return list;
        }

        internal static void Run(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the panel shape first.");
            // a sunk panel's shadow stands for its panel (review, round 6, 2026-12-09)
            var shapes = PanelsModel.WithoutShadows(sel.Cast<Shape>()).Where(s => !PanelsText.IsText(s) && PanelsModel.PieceOf(s) != "ring").ToList();
            if (shapes.Count == 0) throw new ToolStop("Select the panel shape, not its lettering or its lines.");
            if (shapes.Any(s => { try { return s.Type == cdrShapeType.cdrGroupShape; } catch { return true; } }))
                throw new ToolStop("Select the panel shape itself, not a group. Ungroup it first (Ctrl+U).");
            PanelsModel.CheckUnlocked(shapes);

            int pick = ToolDialogs.Choose("Set panel kind",
                (shapes.Count == 1 ? "What is this panel for?" : "What are these " + shapes.Count + " panels for?")
                + " The proportion check uses different ranges for each.",
                "Family name", "Names and dates", "Epitaph", "Clear mark");
            if (pick < 0) return;
            string kind = pick == 0 ? PanelUnit.Family : pick == 1 ? PanelUnit.Names : pick == 2 ? PanelUnit.Epitaph : null;

            ToolKit.Run("Set panel kind", doc =>
            {
                foreach (var s in shapes)
                {
                    ToolKit.SetTag(s, PanelUnit.KindTag, kind);
                    if (kind == null)
                    {
                        if (PanelsModel.PieceOf(s) == null) ToolKit.SetTag(s, PanelUnit.LineTag, null);
                        continue;
                    }
                    // the outline width it has now is the one it keeps when stretched
                    var w = PanelsModel.KeptWidth(s) ?? PanelsModel.LineWidth(s);
                    if (w.HasValue) PanelsModel.KeepWidth(s, w.Value);
                }
            });
            Log.Write("tools: panels: " + shapes.Count + " shapes marked " + (kind ?? "not a panel"));
        }
    }
}
