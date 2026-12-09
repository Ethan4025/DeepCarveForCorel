using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One panel whose lettering does not suit its size: what is wrong, in plain words, and the shapes involved.</summary>
    public sealed class PanelProblem
    {
        /// <summary>One sentence for the person, e.g. "The family name panel is too small for the name: ...".</summary>
        public string Message;
        /// <summary>The panel shape.</summary>
        public Shape Panel;
        /// <summary>The lettering in it.</summary>
        public List<Shape> Lettering = new List<Shape>();
        /// <summary>"family", "names" or "epitaph".</summary>
        public string Kind;
        /// <summary>True when the panel is too small for its lettering (crowded); false when the lettering looks lost in it.</summary>
        public bool Crowded;
    }

    /// <summary>
    /// The panel proportion check: the names and dates against the panel they sit in, and the family name against
    /// its panel. A panel is crowded when its lettering takes more of its width or height than the most allowed, and
    /// the lettering looks lost when it takes less of both than the least allowed. The ranges are settings (percent
    /// of the panel's inside width and height), separately for family-name, names-and-dates and epitaph panels:
    ///
    ///   family name:      width 60–88 %, height 35–75 %   (a family name runs most of the panel, with an end margin
    ///                                                      of about one letter each side)
    ///   names and dates:  width 50–88 %, height 45–85 %   (several lines; the widest line sets the width)
    ///   epitaph:          width 45–85 %, height 40–85 %   (a panel holding only an epitaph: lines of smaller
    ///                                                      lettering, often centered, with more room at the ends)
    ///
    /// Panels are the ones the Panels group built and shapes marked as panels (Set panel kind). Only lettering is
    /// measured: text, and anything tagged with an engraving type. Never changes the drawing.
    /// </summary>
    public static class PanelsCheck
    {
        internal const string FamilyWMin = "panels.check-family-wmin", FamilyWMax = "panels.check-family-wmax";
        internal const string FamilyHMin = "panels.check-family-hmin", FamilyHMax = "panels.check-family-hmax";
        internal const string NamesWMin = "panels.check-names-wmin", NamesWMax = "panels.check-names-wmax";
        internal const string NamesHMin = "panels.check-names-hmin", NamesHMax = "panels.check-names-hmax";
        internal const string EpitaphWMin = "panels.check-epitaph-wmin", EpitaphWMax = "panels.check-epitaph-wmax";
        internal const string EpitaphHMin = "panels.check-epitaph-hmin", EpitaphHMax = "panels.check-epitaph-hmax";

        /// <summary>The allowed range of lettering size to panel size, as fractions.</summary>
        internal struct Range
        {
            public double WMin, WMax, HMin, HMax;
        }

        internal static Range For(string kind)
        {
            bool fam = kind == PanelUnit.Family, epi = kind == PanelUnit.Epitaph;
            string K(string f, string n, string e) => fam ? f : epi ? e : n;
            var r = new Range
            {
                WMin = ToolSettings.Number(K(FamilyWMin, NamesWMin, EpitaphWMin)) / 100,
                WMax = ToolSettings.Number(K(FamilyWMax, NamesWMax, EpitaphWMax)) / 100,
                HMin = ToolSettings.Number(K(FamilyHMin, NamesHMin, EpitaphHMin)) / 100,
                HMax = ToolSettings.Number(K(FamilyHMax, NamesHMax, EpitaphHMax)) / 100
            };
            if (!(r.WMax > 0)) r.WMax = 1; if (!(r.HMax > 0)) r.HMax = 1;
            if (r.WMin > r.WMax) r.WMin = r.WMax;
            if (r.HMin > r.HMax) r.HMin = r.HMax;
            return r;
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            SettingDef S(string key, string label, string help, double def) =>
                new SettingDef { Key = key, Group = "Panels", Label = label, Help = help, Unit = "%", Default = def, Min = 5, Max = 100 };
            yield return S(FamilyWMin, "Family name: least width", "The family name should run at least this much of its panel's inside width, or it looks lost.", 60);
            yield return S(FamilyWMax, "Family name: most width", "More than this much of the panel's inside width and the family name is crowded.", 88);
            yield return S(FamilyHMin, "Family name: least height", "The family name should be at least this much of its panel's inside height.", 35);
            yield return S(FamilyHMax, "Family name: most height", "More than this much of the panel's inside height and the family name is crowded.", 75);
            yield return S(NamesWMin, "Names and dates: least width", "The widest line of names and dates should run at least this much of its panel's inside width.", 50);
            yield return S(NamesWMax, "Names and dates: most width", "More than this much of the panel's inside width and the names and dates are crowded.", 88);
            yield return S(NamesHMin, "Names and dates: least height", "The names and dates should fill at least this much of their panel's inside height.", 45);
            yield return S(NamesHMax, "Names and dates: most height", "More than this much of the panel's inside height and the names and dates are crowded.", 85);
            yield return S(EpitaphWMin, "Epitaph: least width", "The widest line of an epitaph should run at least this much of its panel's inside width (a panel with only an epitaph in it).", 45);
            yield return S(EpitaphWMax, "Epitaph: most width", "More than this much of the panel's inside width and the epitaph is crowded.", 85);
            yield return S(EpitaphHMin, "Epitaph: least height", "The epitaph should fill at least this much of its panel's inside height.", 40);
            yield return S(EpitaphHMax, "Epitaph: most height", "More than this much of the panel's inside height and the epitaph is crowded.", 85);
        }

        // ------------------------------------------------------------------ the check (public: proof preflight calls it)

        /// <summary>The problem panels on a page (every layer). Never throws, never changes the drawing.</summary>
        public static List<PanelProblem> Check(Page page)
        {
            if (page == null) return new List<PanelProblem>();
            Document doc = null;
            try { doc = page.Parent.Parent; } catch { }
            return Inches(doc, () => Problems(PanelsModel.Units(PanelsModel.PageShapes(page))));
        }

        /// <summary>
        /// The problem panels among <paramref name="shapes"/>: the panels in the range, and the panels the range's
        /// lettering sits in (the lettering is looked for on the whole page). Never throws, never changes the drawing.
        /// </summary>
        public static List<PanelProblem> Check(ShapeRange shapes)
        {
            var none = new List<PanelProblem>();
            if (shapes == null || shapes.Count == 0) return none;
            Document doc = null;
            try { doc = shapes[1].Page.Parent.Parent; } catch { }
            return Inches(doc, () =>
            {
                var units = PanelsModel.UnitsNear(shapes[1]);
                if (units == null || units.Count == 0) return none;
                var picked = new List<PanelUnit>();
                foreach (Shape s in shapes)
                {
                    foreach (var u in Involved(s, units))
                        if (!picked.Contains(u)) picked.Add(u);
                }
                return Problems(picked);
            });
        }

        /// <summary>The problems as plain sentences (for a preflight list).</summary>
        public static List<string> Messages(ShapeRange shapes) => Check(shapes).Select(p => p.Message).ToList();

        // a shape and, for a group, what is in it
        internal static IEnumerable<PanelUnit> Involved(Shape s, List<PanelUnit> units, int depth = 0)
        {
            PanelUnit u = null;
            try { u = PanelsModel.UnitOf(s, units); } catch { }
            if (u != null) { yield return u; yield break; }
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (!group || depth > 4) yield break;
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids)
                foreach (var x in Involved(c, units, depth + 1)) yield return x;
        }

        private static List<PanelProblem> Inches(Document doc, Func<List<PanelProblem>> read)
        {
            if (doc == null) return new List<PanelProblem>();
            var unit = doc.Unit;
            try { doc.Unit = cdrUnit.cdrInch; return read(); }
            catch (Exception ex) { Log.Write("tools: panels: proportion check failed: " + ex.Message); return new List<PanelProblem>(); }
            finally { try { doc.Unit = unit; } catch { } }
        }

        internal static List<PanelProblem> Problems(IEnumerable<PanelUnit> units)
        {
            var list = new List<PanelProblem>();
            foreach (var u in units)
            {
                try
                {
                    var p = Judge(u);
                    if (p != null) list.Add(p);
                }
                catch (Exception ex) { Log.Write("tools: panels: a panel was not checked: " + ex.Message); }
            }
            return list;
        }

        private static string Pct(double v) => Math.Round(v * 100).ToString("0") + "%";

        /// <summary>The problem with one panel, or null when it is fine (or has no lettering).</summary>
        internal static PanelProblem Judge(PanelUnit u)
        {
            if (u.Contents.Count == 0 || u.Box.W <= 0.01 || u.Box.H <= 0.01) return null;
            var kind = u.Kind;
            var r = For(kind);
            var c = u.ContentBox;
            double wr = c.W / u.Box.W, hr = c.H / u.Box.H;
            bool fam = kind == PanelUnit.Family, epi = kind == PanelUnit.Epitaph;
            string what = "The " + PanelUnit.Words(kind);
            string text = fam ? "the name" : epi ? "the epitaph" : "the lettering";
            string fix = " Panels > Fit panel to names sizes it.";

            string msg = null;
            bool crowded = false;
            if (wr > r.WMax + 1e-6 || hr > r.HMax + 1e-6)
            {
                crowded = true;
                msg = wr > r.WMax + 1e-6
                    ? what + " is too small for " + text + ": " + text + " fills " + Pct(wr) + " of its width (" + Pct(r.WMax) + " at most)." + fix
                    : what + " is too small for " + text + ": " + text + " fills " + Pct(hr) + " of its height (" + Pct(r.HMax) + " at most)." + fix;
            }
            else if (wr < r.WMin - 1e-6 && hr < r.HMin - 1e-6)
            {
                msg = what + " is too big: " + text + " fills only " + Pct(wr) + " of its width and " + Pct(hr) + " of its height ("
                    + Pct(r.WMin) + " and " + Pct(r.HMin) + " at least), so it looks lost." + fix;
            }
            else if (wr < r.WMin - 1e-6)
            {
                msg = what + " is too wide: " + text + " fills only " + Pct(wr) + " of its width (" + Pct(r.WMin) + " at least)." + fix;
            }
            else if (hr < r.HMin - 1e-6)
            {
                msg = what + " is too tall: " + text + " fills only " + Pct(hr) + " of its height (" + Pct(r.HMin) + " at least)." + fix;
            }
            if (msg == null) return null;
            var p = new PanelProblem { Message = msg, Panel = u.Panel, Kind = kind, Crowded = crowded };
            p.Lettering.AddRange(u.Contents);
            return p;
        }

        // ------------------------------------------------------------------ the tool

        /// <summary>"Check panel proportions": the selection's panels (the page's when nothing is selected, after asking); selects the problem panels.</summary>
        internal static void Run(ToolArgs a)
        {
            var doc = ToolKit.Doc;
            ShapeRange sel = null;
            try { sel = doc.SelectionRange; } catch { }
            bool page = sel == null || sel.Count == 0;
            Page pg = null;
            try { pg = doc.ActivePage; } catch { }
            if (pg == null) throw new ToolStop("Open a page of the drawing first.");
            if (page && !ToolDialogs.Confirm("Check panel proportions", "Nothing is selected. Check every panel on this page?", "Check page", "Cancel"))
                return;

            int count = 0;
            var problems = ToolKit.Look(d =>
            {
                List<PanelUnit> units = PanelsModel.Units(PanelsModel.PageShapes(pg));
                if (!page)
                {
                    var picked = new List<PanelUnit>();
                    foreach (Shape s in sel)
                        foreach (var u in Involved(s, units))
                            if (!picked.Contains(u)) picked.Add(u);
                    units = picked;
                }
                count = units.Count(u => u.Contents.Count > 0);
                return Problems(units);
            });

            if (count == 0)
                throw new ToolStop(page
                    ? "There are no panels with lettering on this page. Panels built with Build panel, and shapes marked with Set panel kind, are checked."
                    : "The selection has no panel with lettering in it. Select the panels (or nothing, to check the whole page).");

            if (problems.Count == 0)
            {
                ToolDialogs.Info("Check panel proportions", (count == 1 ? "The panel looks right" : "All " + count + " panels look right") + " for their lettering.");
                return;
            }
            try
            {
                doc.ClearSelection();
                foreach (var p in problems) { try { p.Panel.AddToSelection(); } catch { } }
            }
            catch { }
            ToolDialogs.Info("Check panel proportions",
                problems.Count + " of " + count + (count == 1 ? " panel needs" : " panels need") + " a look (selected now):\n\n"
                + string.Join("\n\n", problems.Select(p => p.Message)));
        }
    }
}
