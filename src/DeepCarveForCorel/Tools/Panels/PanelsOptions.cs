using System;
using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The settings of "Build panel" (the Standard panels section of the Panels and spacing panel).
    /// Lengths are inches. Saved as one object under "panels.defaults" by "Save as defaults";
    /// the toolbar's "Build panel" always uses the saved values.
    /// </summary>
    internal sealed class PanelsOptions
    {
        public const string Key = "panels.defaults";

        /// <summary>"frost" (frost panel only), "single" (frost + hard line), "single-frost"
        /// (frost + hard line + outer frost band) or "double" (frost + hard line + frost bar + hard line).</summary>
        public string Type = "single";
        public double Hard = 0.09;
        public double Frost = 0.125;
        public double Bar = 0.25;
        public bool Scallop = false;
        public double Radius = 0.75;
        /// <summary>Build the lines inward so the outer edge stays on the shape.</summary>
        public bool Inside = false;
        /// <summary>Solid K10 and K100 pieces; off = one combined outline curve for cutting.</summary>
        public bool Filled = true;
        /// <summary>Replace the panel shape with its bounding rectangle (off for arched or serpentine panels).</summary>
        public bool Recreate = true;
        /// <summary>Build this far outside (+) or inside (−) the selected shape, which is kept.</summary>
        public double Offset = 0;
        /// <summary>Baseline of one line to the cap height of the next.</summary>
        public double TextSpacing = 0.375;
        /// <summary>Above the first line and below the last; null = the text spacing.</summary>
        public double? PanelSpacing = null;
        /// <summary>Left and right margin (or the whole width when <see cref="FixedWidth"/>); null = the largest cap height.</summary>
        public double? EndSpacing = null;
        /// <summary>The "E" setting: <see cref="EndSpacing"/> is the total panel width.</summary>
        public bool FixedWidth = false;
        /// <summary>
        /// Always "in" (owner Q12, 2026-12-07: Panels is inches only). A saved "mm" from before reads as inches; the values
        /// were always kept in inches, so nothing else changes. Kept so older saved defaults still read.
        /// </summary>
        public string Units = "in";

        private static readonly string[] Types = { "frost", "single", "single-frost", "double" };

        /// <summary>The saved defaults, or the shop standard when nothing was saved.</summary>
        public static PanelsOptions Saved()
        {
            var o = ToolSettings.Get<PanelsOptions>(Key) ?? new PanelsOptions();
            o.Units = "in";   // a saved mm choice reads as inches
            return o;
        }

        public void Save() => ToolSettings.Put(Key, this);

        /// <summary>The rings around the frost panel, inside out: (from, to, K) measured from the frost panel's edge.</summary>
        public List<(double From, double To, int K)> Rings()
        {
            var r = new List<(double, double, int)>();
            switch (Type)
            {
                case "single":
                    r.Add((0, Hard, 100));
                    break;
                case "single-frost":
                    r.Add((0, Hard, 100));
                    r.Add((Hard, Hard + Frost, 10));
                    break;
                case "double":
                    r.Add((0, Hard, 100));
                    r.Add((Hard, Hard + Bar, 10));
                    r.Add((Hard + Bar, Hard + Bar + Hard, 100));
                    break;
            }
            return r;
        }

        /// <summary>How thick the lines around the frost panel are altogether.</summary>
        public double Thickness() { var r = Rings(); return r.Count == 0 ? 0 : r[r.Count - 1].To; }

        /// <summary>Stops with a message when a value cannot make a panel.</summary>
        public void Check()
        {
            if (Array.IndexOf(Types, Type) < 0) Type = "single";
            Positive(Hard, "Line Width");
            if (Type == "single-frost") Positive(Frost, "Steeled band");
            if (Type == "double") Positive(Bar, "Bar line");
            if (Scallop) Positive(Radius, "Scallop radius");
            if (TextSpacing < 0 || TextSpacing > 100) throw new ToolStop("Text spacing must be between 0 and 100 inches.");
            if (PanelSpacing.HasValue && (PanelSpacing < 0 || PanelSpacing > 100)) throw new ToolStop("Panel spacing must be between 0 and 100 inches (or empty for auto).");
            if (EndSpacing.HasValue && (EndSpacing < 0 || EndSpacing > 1000)) throw new ToolStop("End spacing must be between 0 and 1000 inches (or empty for auto).");
            if (Math.Abs(Offset) > 100) throw new ToolStop("Offset must be between -100 and 100 inches.");
            Units = "in";
        }

        private static void Positive(double v, string name)
        {
            if (!(v > 0) || v > 100) throw new ToolStop(name + " must be more than 0 and at most 100 inches.");
        }
    }
}
