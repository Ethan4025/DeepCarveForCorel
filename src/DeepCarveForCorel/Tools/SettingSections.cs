using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The sections of the DeepCarve Settings docker (ui\settings.html), and which section every setting lands in. A
    /// SettingDef may name its section itself (<see cref="SettingDef.Section"/>, a section id below); otherwise
    /// <see cref="Of"/> works it out from the key (the table below), then from the toolbar group. Every setting always
    /// lands in a section ("advanced" when nothing else fits), so a new SettingDef shows up without a change here.
    /// Design B (2026-12-06): the page shows tabs (Shop, Lettering, Engraving, Panels, Stones, Granite, Checks, Plot,
    /// Proofs) and decides itself where each key goes (LAYOUT in ui\settings-layout.js); these sections only place a key the page's
    /// layout does not name, in its tab's "More settings" group, so nothing is ever left out.
    /// </summary>
    internal static class SettingSections
    {
        public sealed class Sec
        {
            public string Id, Title, Intro;
        }

        /// <summary>The sections, in the order the page shows them.</summary>
        public static readonly Sec[] All =
        {
            new Sec { Id = "shop", Title = "Shop & folders", Intro = "Where the shop's settings are kept and the folders DeepCarve reads and saves in." },
            new Sec { Id = "files", Title = "Files & storage", Intro = "Where DeepCarve Files keeps your documents on this PC." },
            new Sec { Id = "lettering", Title = "Lettering", Intro = "Fonts and sizes for the family name, names and dates and epitaph, the lot number and lettering looks." },
            new Sec { Id = "engraving", Title = "Engraving", Intro = "Engraving types: the color table, the shop's own types and outline letters." },
            new Sec { Id = "panels", Title = "Panels", Intro = "Panel margins, spacing and line width." },
            new Sec { Id = "tolerances", Title = "Tolerances & checks", Intro = "Every smallest size, gap and limit the checks use, together." },
            new Sec { Id = "colors", Title = "Colors", Intro = "The paint colors, the shop finish shades and the granite color groups." },
            new Sec { Id = "granite", Title = "Granite & finishes", Intro = "Granite library, granite options, finish swatches, etching and bas-relief." },
            new Sec { Id = "shapes", Title = "Shapes & pieces", Intro = "Stone shapes, bands, moldings, inserts and snapping pieces together." },
            new Sec { Id = "shapebuilder", Title = "Shape Builder", Intro = "The Shape Builder docker: sizes, end view, granite, quote services and admin tools." },
            new Sec { Id = "plot", Title = "Lines, plot & PDF", Intro = "Line widths, plot pages, marks and PDF exports." },
            new Sec { Id = "proofs", Title = "Proofs & time", Intro = "What goes on proofs, and the design time tracker." },
            new Sec { Id = "pricing", Title = "Letter count", Intro = "How letters are counted." },
            new Sec { Id = "advanced", Title = "Advanced", Intro = "Everything else." },
        };

        public static object List() => All.Select(s => new { id = s.Id, title = s.Title, intro = s.Intro }).ToList();

        public static bool Known(string id) => All.Any(s => s.Id == id);

        // key (exact, or a prefix ending in "." or "-") -> section, sub-heading. First match wins: exact keys and longer
        // prefixes first.
        private static readonly (string Key, string Section, string Sub)[] Map =
        {
            ("shop.", "shop", null),
            ("paths.", "shop", "Folders"),
            ("shapebuilder.folder", "shop", "Folders"),
            ("files.", "files", null),

            ("engraving.", "engraving", null),
            ("lettering.engrave-extras", "engraving", null),
            ("lettering.outline-band", "engraving", "Outline letters"),
            ("lettering.advisor", "engraving", "Checks"),

            ("lettering.size-check", "tolerances", "Letter sizes"),
            ("lettering.min-", "tolerances", "Letter sizes"),
            ("lettering.group-min.", "tolerances", "Letter sizes"),
            ("lettering.font-mix", "tolerances", "Letter sizes"),
            ("lines.blast-min", "tolerances", "Lines and cleanup"),
            ("lines.small", "tolerances", "Lines and cleanup"),
            ("lines.cleanup", "tolerances", "Lines and cleanup"),
            ("lines.reduce", "tolerances", "Lines and cleanup"),
            ("lines.vectorize-min", "tolerances", "Lines and cleanup"),
            ("panels.check-", "tolerances", "Panel fill"),
            ("proofs.layout-", "tolerances", "Layout check before a proof"),
            ("shapes.pieces-snap-distance", "tolerances", "Pieces"),
            ("time.many-revisions", "proofs", "Time tracker"),

            ("lettering.count-", "pricing", "Letter count"),

            ("lettering.role-", "lettering", "Family name, names and dates, epitaph"),
            ("lettering.lot-", "lettering", "Lot number"),
            ("text.sizes", "lettering", "Letter Size"),       // Lettering tab values, shown in Settings too
            ("text.key-char", "lettering", "Letter Size"),
            ("text.", "lettering", "Lettering looks"),
            ("lettering.", "lettering", null),

            ("panels.fit-", "panels", "Fit to panel"),
            ("panels.space-", "panels", "Spacing tools"),            // gaps and how they are measured (.mode: Panels tab values)
            ("panels.", "panels", "Panel tools"),

            ("fills.relief-", "granite", "Etching and bas-relief"),
            ("fills.etch-", "granite", "Etching and bas-relief"),
            ("fills.finish-", "granite", "Finish swatches"),
            ("fills.ask-cut-finish", "granite", "Finish picker"),
            ("fills.", "granite", "Granite presets"),
            ("shapebuilder.photo-size", "shapebuilder", "Granite"),
            ("shapebuilder.auto-gemstone", "shapebuilder", "Granite"),
            ("shapebuilder.quote-", "shapebuilder", "Quote: sandblast and etching"),   // round 11 (SbArt)
            ("shapebuilder.", "shapebuilder", null),

            ("shapes.pieces-", "shapes", "Pieces"),
            ("shapes.band-", "shapes", "Bands"),
            ("shapes.molding-", "shapes", "Moldings"),
            ("shapes.", "shapes", null),

            ("lines.", "plot", "Lines"),
            ("plot.pdf-", "plot", "PDF"),
            ("plot.", "plot", "Plot pages"),

            ("proofs.", "proofs", "Proofs"),
            ("time.", "proofs", "Time tracker"),

            ("arrange.", "advanced", "Arrange"),
            ("macros.date-new-pages", "advanced", "Drawings"),       // a page name of new drawings (design B: Shop > CorelDRAW)
            ("macros.", "advanced", "Arrange"),
            ("tools.", "advanced", "Drawings"),
        };

        /// <summary>The section (and sub-heading, or null) of a setting.</summary>
        public static void Of(string key, string group, string own, out string section, out string sub)
        {
            sub = null;
            key = key ?? "";
            foreach (var m in Map)
            {
                bool hit = m.Key.EndsWith(".") || m.Key.EndsWith("-") ? key.StartsWith(m.Key, StringComparison.Ordinal) : key == m.Key;
                if (!hit) continue;
                section = m.Section; sub = m.Sub;
                if (!string.IsNullOrEmpty(own) && Known(own) && own != section) { section = own; sub = null; }
                return;
            }
            if (!string.IsNullOrEmpty(own) && Known(own)) { section = own; return; }
            switch (ToolCatalog.GroupName(group ?? ""))
            {
                case "Granite": section = "granite"; break;
                case "Panels": section = "panels"; break;
                case "Lettering": section = "lettering"; break;
                case "Shapes": section = "shapes"; break;
                case "Lines":
                case "Plot": section = "plot"; break;
                case "Proofs":
                case "Time tracker": section = "proofs"; break;
                default: section = "advanced"; break;
            }
        }
    }
}
