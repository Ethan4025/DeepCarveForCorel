using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "Fit panel to names": the selected panel (or the panel the selected lettering sits in) is resized around its
    /// lettering, with the end and top/bottom margins from Settings, kept inside the proportion check's ranges, so it
    /// passes Check panel proportions. The lines around it are made again at the same width, its outline keeps its
    /// width, a rectangle keeps its corner radius and a built scalloped panel is scalloped again. One undo step.
    ///
    /// Margins: a names-and-dates panel and an epitaph panel use fixed margins (inches, each its own settings). A family-name panel's margins grow with the
    /// family name's letter height (a multiple of it), never smaller than their smallest-inches settings.
    /// </summary>
    internal static class PanelsFit
    {
        // names and dates (the keys are the old "Fit panel" margins, so saved shop values carry over)
        public const string SideKey = "panels.fit-side";
        public const string TopKey = "panels.fit-top";
        // family name: multiples of the letter height, and the smallest margins in inches
        public const string FamilySideKey = "panels.fit-family-side";
        public const string FamilyTopKey = "panels.fit-family-top";
        public const string FamilySideMinKey = "panels.fit-family-side-min";
        public const string FamilyTopMinKey = "panels.fit-family-top-min";
        // epitaph panels (a panel with only an epitaph in it): fixed margins (inches), like names and dates
        public const string EpitaphSideKey = "panels.fit-epitaph-side";
        public const string EpitaphTopKey = "panels.fit-epitaph-top";

        private const string Times = "× letter height";

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = SideKey, Group = "Panels", Label = "Names and dates: end margin",
                Help = "Space Fit panel to names leaves left and right of the widest line of names and dates (more if the panel would look crowded).",
                Unit = "in", Default = 1.0, Min = 0, Max = 24
            };
            yield return new SettingDef
            {
                Key = TopKey, Group = "Panels", Label = "Names and dates: top and bottom margin",
                Help = "Space Fit panel to names leaves above the first line's capitals and below the last baseline of names and dates.",
                Unit = "in", Default = 0.5, Min = 0, Max = 24
            };
            yield return new SettingDef
            {
                Key = FamilySideKey, Group = "Panels", Label = "Family name: end margin",
                Help = "Space Fit panel to names leaves left and right of the family name, as a part of its letter height (0.5 = half a letter).",
                Unit = Times, Default = 0.5, Min = 0, Max = 10
            };
            yield return new SettingDef
            {
                Key = FamilySideMinKey, Group = "Panels", Label = "Family name: smallest end margin",
                Help = "The family name's end margin is never less than this, however short the letters are.",
                Unit = "in", Default = 0.75, Min = 0, Max = 24
            };
            yield return new SettingDef
            {
                Key = FamilyTopKey, Group = "Panels", Label = "Family name: top and bottom margin",
                Help = "Space Fit panel to names leaves above and below the family name, as a part of its letter height (0.25 = a quarter of a letter).",
                Unit = Times, Default = 0.25, Min = 0, Max = 10
            };
            yield return new SettingDef
            {
                Key = FamilyTopMinKey, Group = "Panels", Label = "Family name: smallest top and bottom margin",
                Help = "The family name's top and bottom margin is never less than this, however short the letters are.",
                Unit = "in", Default = 0.375, Min = 0, Max = 24
            };
            yield return new SettingDef
            {
                Key = EpitaphSideKey, Group = "Panels", Label = "Epitaph: end margin",
                Help = "Space Fit panel to names leaves left and right of the widest line of an epitaph panel (more if the panel would look crowded).",
                Unit = "in", Default = 1.0, Min = 0, Max = 24
            };
            yield return new SettingDef
            {
                Key = EpitaphTopKey, Group = "Panels", Label = "Epitaph: top and bottom margin",
                Help = "Space Fit panel to names leaves above the first line's capitals and below the last baseline of an epitaph panel.",
                Unit = "in", Default = 0.5, Min = 0, Max = 24
            };
        }

        /// <summary>The margins (inches) Settings give, for the panel's kind.</summary>
        private sealed class Margins
        {
            public double NamesSide, NamesTop;
            public double FamSide, FamTop, FamSideMin, FamTopMin;
            public double EpiSide, EpiTop;

            public static Margins Saved() => new Margins
            {
                EpiSide = Safe(ToolSettings.Number(EpitaphSideKey)),
                EpiTop = Safe(ToolSettings.Number(EpitaphTopKey)),
                NamesSide = Safe(ToolSettings.Number(SideKey)),
                NamesTop = Safe(ToolSettings.Number(TopKey)),
                FamSide = Safe(ToolSettings.Number(FamilySideKey)),
                FamTop = Safe(ToolSettings.Number(FamilyTopKey)),
                FamSideMin = Safe(ToolSettings.Number(FamilySideMinKey)),
                FamTopMin = Safe(ToolSettings.Number(FamilyTopMinKey))
            };

            private static double Safe(double v) => double.IsNaN(v) || double.IsInfinity(v) || v < 0 ? 0 : v;
        }

        internal static void Run(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select a panel, or the lettering in it.");
            var shapes = sel.Cast<Shape>().ToList();
            var units = ToolKit.Look(d =>
            {
                var all = PanelsModel.UnitsNear(shapes[0]) ?? new List<PanelUnit>();
                var picked = new List<PanelUnit>();
                foreach (var s in shapes)
                    foreach (var u in PanelsCheck.Involved(s, all))
                        if (!picked.Contains(u)) picked.Add(u);
                return picked;
            });
            if (units.Count == 0)
                throw new ToolStop("Select a panel, or the lettering in it. Panels made with Build panel, and shapes marked with Set panel kind, can be fitted.");
            var empty = units.Where(u => u.Contents.Count == 0).ToList();
            units = units.Where(u => u.Contents.Count > 0).ToList();
            if (units.Count == 0) throw new ToolStop("There is no lettering in the panel to fit it around.");

            foreach (var u in units)
            {
                PanelsModel.CheckUnlocked(new[] { u.Panel }.Concat(u.Rings));
                double rot = 0;
                try { rot = u.Panel.RotationAngle; } catch { }
                if (Math.Abs(rot % 360) > 0.01) throw new ToolStop("The panel is turned. Fit panel to names works on panels that are straight.");
            }

            var m = Margins.Saved();
            var made = ToolKit.Run("Fit panel to names", doc =>
            {
                var panels = new List<Shape>();
                foreach (var u in units)
                {
                    var to = Target(u, m);
                    panels.Add(PanelsModel.Resize(u, to));
                }
                doc.ClearSelection();
                foreach (var p in panels) { try { p.AddToSelection(); } catch { } }
                return panels.Count;
            });
            Log.Write("tools: panels: fitted " + made + " panels");
            if (empty.Count > 0)
                ToolDialogs.Info("Fit panel to names", (empty.Count == 1 ? "One selected panel has" : empty.Count + " selected panels have") + " no lettering in it and was left as it was.");
        }

        /// <summary>The panel's new inside box around its lettering (inches; inside ToolKit.Run, as lettering is measured with a temporary copy).</summary>
        private static PanelBox Target(PanelUnit u, Margins m)
        {
            // the box the check measures (whole shapes) and the lettering block the shop spaces by (capitals to baseline)
            var box = u.ContentBox;
            var kind = u.Kind;
            bool fam = kind == PanelUnit.Family;
            double capTop = double.MinValue, baseLine = double.MaxValue;
            double letter = 0, letterAny = 0;
            foreach (var c in u.Contents)
            {
                var it = PanelsText.Measure(c);
                capTop = Math.Max(capTop, it.CapTop);
                baseLine = Math.Min(baseLine, it.LastBase);
                if (!fam) continue;
                // the family name's letter height: a text's cap height, other lettering (turned to curves) its height
                double h = it.IsText && it.CapHeight > 0 ? it.CapHeight : it.Top - it.Bottom;
                if (!(h > 0)) continue;
                letterAny = Math.Max(letterAny, h);
                if (PanelsKind.RoleOf(c) == "family") letter = Math.Max(letter, h);
            }
            if (!(capTop > baseLine)) { capTop = box.T; baseLine = box.B; }
            if (!(letter > 0)) letter = letterAny;

            double side, top;
            if (fam)
            {
                side = Math.Max(m.FamSideMin, m.FamSide * letter);
                top = Math.Max(m.FamTopMin, m.FamTop * letter);
            }
            else if (kind == PanelUnit.Epitaph)
            {
                side = m.EpiSide;
                top = m.EpiTop;
            }
            else
            {
                side = m.NamesSide;
                top = m.NamesTop;
            }

            var r = PanelsCheck.For(kind);
            double w = box.W + 2 * side;
            double h2 = capTop - baseLine + 2 * top;
            // inside the check's ranges (measured on the whole shapes), so the fitted panel passes the check
            w = Clamp(w, box.W / Math.Max(0.05, r.WMax), r.WMin > 0 ? box.W / r.WMin : double.MaxValue);
            h2 = Clamp(h2, box.H / Math.Max(0.05, r.HMax), r.HMin > 0 ? box.H / r.HMin : double.MaxValue);
            w = Math.Max(w, box.W + 0.02);
            h2 = Math.Max(h2, box.H + 0.02);

            double cx = box.CX;
            double cy = (capTop + baseLine) / 2;
            // keep every letter inside (accents and descenders can sit off the capital block)
            if (cy + h2 / 2 < box.T + 0.01) cy = box.T + 0.01 - h2 / 2;
            if (cy - h2 / 2 > box.B - 0.01) cy = box.B - 0.01 + h2 / 2;
            return new PanelBox(cx - w / 2, cy + h2 / 2, cx + w / 2, cy - h2 / 2);
        }

        private static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(Math.Max(min, max), v));
    }
}
