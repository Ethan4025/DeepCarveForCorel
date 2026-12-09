using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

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
        /// (frost + hard line + outer frost band), "double" (frost + hard line + frost bar + hard line) or "sunk" (a sunk
        /// panel: the panel area with no lines and a very light shadow inside; owner Q10-2, 2026-12-08).</summary>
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

        // "sunk" added 2026-12-09 (emblem plan 11.7, round 6; owner Q10-2: no lines and a very light shadow inside)
        private static readonly string[] Types = { "frost", "single", "single-frost", "double", "sunk" };

        /// <summary>True for a line style Build panel knows ("frost", "single", "single-frost", "double", "sunk").</summary>
        public static bool IsType(string t) => t != null && Array.IndexOf(Types, t) >= 0;

        /// <summary>
        /// "DeepCarvePanelBuild" on a built panel's frost piece (or its cutting outline): how it was built, as JSON of
        /// <see cref="ToJson"/>, so the DeepCarve window rebuilds it with its own values (emblem plan 9.5 step 1 and 11.7,
        /// round 6, 2026-12-09).
        /// </summary>
        public const string BuildTag = "DeepCarvePanelBuild";

        /// <summary>The saved defaults, or the shop standard when nothing was saved.</summary>
        public static PanelsOptions Saved()
        {
            var o = ToolSettings.Get<PanelsOptions>(Key) ?? new PanelsOptions();
            o.Units = "in";   // a saved mm choice reads as inches
            return o;
        }

        public void Save() => ToolSettings.Put(Key, this);

        // ------------------------------------------------------------------ the build tag (pure)

        /// <summary>The build values as one JSON object (Type, Hard, Frost, Bar, Scallop, Radius, Inside, Filled, Recreate,
        /// Offset). The text and spacing values are the shop's and are not kept on a panel.</summary>
        public string ToJson()
        {
            var j = new JObject
            {
                ["Type"] = Type, ["Hard"] = Round(Hard), ["Frost"] = Round(Frost), ["Bar"] = Round(Bar), ["Scallop"] = Scallop,
                ["Radius"] = Round(Radius), ["Inside"] = Inside, ["Filled"] = Filled, ["Recreate"] = Recreate, ["Offset"] = Round(Offset),
            };
            return j.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>
        /// A panel's build values from its tag, on top of <paramref name="defaults"/>: a value that is missing or can't be
        /// read keeps the default (the shop's), so a damaged tag still rebuilds. Null when the text is not a JSON object.
        /// Never throws.
        /// </summary>
        public static PanelsOptions FromJson(string json, PanelsOptions defaults)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            JObject j;
            try { j = JObject.Parse(json); } catch { return null; }
            var o = (defaults ?? new PanelsOptions()).Clone();
            var t = j["Type"]?.Type == JTokenType.String ? (string)j["Type"] : null;
            if (IsType(t)) o.Type = t;
            o.Hard = Len(j["Hard"], o.Hard);
            o.Frost = Len(j["Frost"], o.Frost);
            o.Bar = Len(j["Bar"], o.Bar);
            o.Radius = Len(j["Radius"], o.Radius);
            o.Scallop = Flag(j["Scallop"], o.Scallop);
            o.Inside = Flag(j["Inside"], o.Inside);
            o.Filled = Flag(j["Filled"], o.Filled);
            o.Recreate = Flag(j["Recreate"], o.Recreate);
            var off = j["Offset"];
            if (off != null && (off.Type == JTokenType.Float || off.Type == JTokenType.Integer) && Math.Abs((double)off) <= 100) o.Offset = (double)off;
            return o;
        }

        /// <summary>A copy (the text and spacing values too).</summary>
        public PanelsOptions Clone() => (PanelsOptions)MemberwiseClone();

        private static double Round(double v) => Math.Round(v, 5);

        // a length in (0, 100], else the fallback
        private static double Len(JToken t, double fallback)
        {
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) return fallback;
            double v = (double)t;
            return v > 0 && v <= 100 ? v : fallback;
        }

        private static bool Flag(JToken t, bool fallback) => t != null && t.Type == JTokenType.Boolean ? (bool)t : fallback;

        /// <summary>
        /// The build values of a panel built before the build tag (emblem plan 9.5 step 2; round 6, 2026-12-09), read from
        /// its pieces, on top of <paramref name="defaults"/>:
        /// rings (inside out, "from;to;K"): none = Steeled panel only; one K100 = Single line; K100 then K10 = Single line and
        /// steeled band; K100, K10, K100 = Double line, the widths from the rings. <paramref name="shapeTag"/>
        /// "scallop;radius;inset": scalloped with that radius, an inset means built inward. <paramref name="edgesTag"/> (a
        /// cutting outline's "0.09;0.34"): Filled off, and 0, 1, 2 or 3 edges give the style. <paramref name="engrave"/>
        /// "Sunk panel" with no rings: a sunk panel. Anything that can't be read keeps the default. Pure; never throws.
        /// </summary>
        public static PanelsOptions ReadOld(IList<PanelRingSpec> rings, string shapeTag, string edgesTag, PanelsOptions defaults, string engrave = null)
        {
            var o = (defaults ?? new PanelsOptions()).Clone();
            o.Offset = 0;
            try
            {
                if (edgesTag != null)
                {
                    // a cutting outline: its outer edges, inside out
                    var e = new List<double>();
                    bool ok = true;
                    foreach (var part in edgesTag.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && d > 0 && d <= 100) e.Add(d);
                        else ok = false;
                    }
                    e.Sort();
                    if (ok)
                    {
                        o.Filled = false;
                        if (e.Count == 0) o.Type = engrave == EngravingTypes.SunkPanel ? "sunk" : "frost";
                        else if (e.Count == 1) { o.Type = "single"; o.Hard = e[0]; }
                        else if (e.Count == 2) { o.Type = "single-frost"; o.Hard = e[0]; o.Frost = e[1] - e[0]; }
                        else if (e.Count == 3) { o.Type = "double"; o.Hard = e[0]; o.Bar = e[1] - e[0]; }
                    }
                }
                else if (rings != null)
                {
                    var r = new List<PanelRingSpec>();
                    foreach (var x in rings) if (x != null) r.Add(x);
                    r.Sort((a, b) => a.From.CompareTo(b.From));
                    double W(int i) => r[i].To - r[i].From;
                    bool Dark(int i) => r[i].K >= 90 || r[i].K < 0;
                    if (r.Count == 0) o.Type = engrave == EngravingTypes.SunkPanel ? "sunk" : "frost";
                    else if (r.Count == 1 && Dark(0)) { o.Type = "single"; o.Hard = W(0); }
                    else if (r.Count == 2 && Dark(0) && !Dark(1)) { o.Type = "single-frost"; o.Hard = W(0); o.Frost = W(1); }
                    else if (r.Count == 3 && Dark(0) && !Dark(1) && Dark(2)) { o.Type = "double"; o.Hard = W(0); o.Bar = W(1); }
                }
                if (shapeTag != null && shapeTag.StartsWith("scallop;", StringComparison.Ordinal))
                {
                    var p = shapeTag.Split(';');
                    if (p.Length > 1 && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double radius) && radius > 0 && radius <= 100)
                    {
                        o.Scallop = true;
                        o.Radius = radius;
                    }
                    if (p.Length > 2 && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double inset)) o.Inside = inset > 0;
                }
            }
            catch { }
            return o;
        }

        /// <summary>
        /// How far the sunk panel's shadow is moved right and down (owner Q10-2, 2026-12-08: a very light shadow inside):
        /// 3% of the panel's smaller side, kept between 0.05 and 0.15 inches. Pure.
        /// </summary>
        public static double ShadowOffset(double w, double h)
        {
            double side = Math.Min(Math.Abs(w), Math.Abs(h));
            if (double.IsNaN(side) || double.IsInfinity(side)) return 0.05;
            return Math.Max(0.05, Math.Min(0.15, side * 0.03));
        }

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
