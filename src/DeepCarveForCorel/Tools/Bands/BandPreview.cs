using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Band window's pure side (docs\BandBuilder-Plan.md, B5 step 6; 2026-12-14): the window's settings as a band record
    /// and back, a new band's starting settings, and the live preview: the whole band on the stone's outline as an SVG drawn
    /// from the same pure geometry the band is built from (BandGeometry, BandModel), so moving a setting never calls
    /// CorelDRAW (plan: "The live preview is an SVG drawn in the window from pure C# output, with no COM per change").
    /// <see cref="BandWindowSelfTest"/> checks it.
    ///
    /// Owner, 2026-12-14 (answers to the plan): the pattern's finish ("left standing polished, or blasted down into the band
    /// floor") and the fitting ("stretch slightly so whole sections fit, or keep exact size with cut ends") are chosen per
    /// band, so both are in the window and in each band's record. "After placing the band we will add in the name": the
    /// window has no name gap and no name command.
    /// </summary>
    internal static class BandPreview
    {
        // ------------------------------------------------------------------ the settings a new band starts with

        /// <summary>The window's words for where the band goes and for the two per-band choices (the Settings docker
        /// shows them as choices; the record keeps its own short words).</summary>
        internal static readonly string[] Places = { "Along the top", "Straight across" };
        internal static readonly string[] Fits = { "Fit whole sections", "Keep exact size" };
        internal static readonly string[] Finishes = { "Left standing (polished)", "Blasted down" };

        internal const double DefaultOffset = 0.5, DefaultHeight = 1.5, DefaultY = 6, DefaultSectionLength = 3;
        /// <summary>How far a new wrapped band goes onto the front and the back (B5 step 8; typed per band, not remembered).</summary>
        internal const double DefaultWrap = 4;

        /// <summary>
        /// A new band's settings for the window from the saved values (the Settings docker's Bands group, or what the window
        /// was last built with on this PC). <paramref name="number"/> and <paramref name="text"/> read a setting with its
        /// fallback (ToolSettings.Number / Text). Pure.
        /// </summary>
        internal static JObject Defaults(Func<string, double, double> number, Func<string, string, string> text, Func<string, bool, bool> flag)
        {
            double Num(string key, double fallback, double min)
            {
                double v;
                try { v = number(key, fallback); } catch { v = fallback; }
                return double.IsNaN(v) || double.IsInfinity(v) || v < min ? fallback : v;
            }
            string Choice(string key, string[] options)
            {
                string v;
                try { v = text(key, options[0]); } catch { v = options[0]; }
                return options.FirstOrDefault(o => string.Equals(o, (v ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? options[0];
            }
            bool mirror;
            try { mirror = flag(BandWindow.MirrorKey, false); } catch { mirror = false; }
            return new JObject
            {
                ["place"] = Choice(BandWindow.PlaceKey, Places) == Places[1] ? "straight" : "top",
                ["offset"] = Num(BandWindow.OffsetKey, DefaultOffset, 0),
                ["height"] = Num(BandWindow.HeightKey, DefaultHeight, 0.05),
                ["y"] = Num(BandWindow.YKey, DefaultY, 0),
                ["fill"] = "plain",
                ["source"] = "builtin",
                ["builtin"] = BandModel.Builtins.First().Key,
                ["sectionId"] = "",
                ["centreId"] = "",
                ["sectionLength"] = Num(BandWindow.SectionLengthKey, DefaultSectionLength, 0.25),
                ["gap"] = Num(BandWindow.GapKey, 0, 0),
                ["mirror"] = mirror,
                ["fit"] = Choice(BandWindow.FitKey, Fits) == Fits[1] ? "exact" : "whole",
                ["finish"] = Choice(BandWindow.FinishKey, Finishes) == Finishes[1] ? "sunk" : "raised",
                ["wrap"] = "none",
                // owner, 2026-12-14 (answer 6): per band, off for a new band (never remembered)
                ["shapeCarved"] = false,
                ["wrapFront"] = DefaultWrap,
                ["wrapBack"] = DefaultWrap
            };
        }

        // ------------------------------------------------------------------ window settings <-> band record

        /// <summary>
        /// The band record for the window's settings (pure). The window keeps a built-in pattern and a drawn section both
        /// ("source" says which one the band uses), so switching back and forth loses nothing; the record keeps only the one
        /// in use. A plain band keeps no pattern. Numbers that cannot be read take the starting values; the record's own
        /// words are put right by <see cref="BandRecord.Parse"/>. <paramref name="endKey"/>: the end face page the window
        /// works from (B5 step 8): only then can "wrap" ("part" or "all") wrap the band round the corners.
        /// </summary>
        internal static BandRecord RecordFrom(JObject s, BandRecord.PieceRef piece = null, string id = null, string endKey = null)
        {
            s = s ?? new JObject();
            double Num(string key, double fallback)
            {
                var t = s[key];
                if (t == null || t.Type == JTokenType.Null) return fallback;
                try
                {
                    double v = t.Type == JTokenType.String ? double.Parse((string)t, NumberStyles.Float, CultureInfo.InvariantCulture) : (double)t;
                    return double.IsNaN(v) || double.IsInfinity(v) ? fallback : v;
                }
                catch { return fallback; }
            }
            string Word(string key) => s[key] != null && s[key].Type == JTokenType.String ? ((string)s[key]).Trim() : null;
            bool Flag(string key) { try { return s[key] != null && s[key].Type == JTokenType.Boolean && (bool)s[key]; } catch { return false; } }

            var r = new BandRecord
            {
                Id = string.IsNullOrEmpty(id) ? "window" : id,
                Piece = piece,
                Place = Word("place") == "straight" ? "straight" : "top",
                Offset = Num("offset", DefaultOffset),
                Height = Num("height", DefaultHeight),
                Y = Num("y", DefaultY),
                Fill = Word("fill") == "pattern" ? "pattern" : "plain",
                ShapeCarved = Flag("shapeCarved")
            };
            if (r.Fill == "pattern")
            {
                bool own = Word("source") == "own";
                string section = Word("sectionId"), builtin = Word("builtin"), centre = Word("centreId");
                r.Pattern = new BandRecord.PatternRef
                {
                    Builtin = own ? null : (string.IsNullOrEmpty(builtin) ? null : builtin),
                    SectionId = own ? (string.IsNullOrEmpty(section) ? null : section) : null,
                    CentreId = string.IsNullOrEmpty(centre) ? null : centre,
                    Gap = Math.Max(0, Num("gap", 0)),
                    Mirror = Flag("mirror"),
                    Fit = Word("fit") == "exact" ? "exact" : "whole",
                    Finish = Word("finish") == "sunk" ? "sunk" : "raised"
                };
            }
            var wrap = Word("wrap");
            if (!string.IsNullOrEmpty(endKey) && (wrap == "part" || wrap == "all"))
            {
                r.Wrap = new BandRecord.WrapRef { EndKey = endKey, All = wrap == "all", Front = Num("wrapFront", DefaultWrap), Back = Num("wrapBack", DefaultWrap) };
                r.Part = "end";
            }
            var fixedUp = BandRecord.Parse(r.ToJson()) ?? r;
            if (string.IsNullOrEmpty(id)) fixedUp.Id = null;
            return fixedUp;
        }

        /// <summary>
        /// The window's settings for a band's record (pure), over <paramref name="start"/> (the window's settings now, or
        /// the starting ones), so what the record does not say (the other pattern source, the section length) is kept.
        /// </summary>
        internal static JObject SettingsOf(BandRecord r, JObject start = null)
        {
            var s = start != null ? (JObject)start.DeepClone() : new JObject();
            if (r == null) return s;
            s["place"] = r.Straight ? "straight" : "top";
            s["offset"] = r.Offset;
            s["height"] = r.Height;
            s["y"] = r.Y;
            s["fill"] = r.Patterned ? "pattern" : "plain";
            if (r.Pattern != null)
            {
                if (r.Pattern.SectionId != null) { s["source"] = "own"; s["sectionId"] = r.Pattern.SectionId; }
                else if (r.Pattern.Builtin != null) { s["source"] = "builtin"; s["builtin"] = r.Pattern.Builtin; }
                s["centreId"] = r.Pattern.CentreId ?? "";
                s["gap"] = r.Pattern.Gap;
                s["mirror"] = r.Pattern.Mirror;
                s["fit"] = r.Pattern.Fit == "exact" ? "exact" : "whole";
                s["finish"] = r.Pattern.Finish == "sunk" ? "sunk" : "raised";
            }
            s["shapeCarved"] = r.ShapeCarved;
            s["wrap"] = r.Wrap == null ? "none" : r.Wrap.All ? "all" : "part";
            if (r.Wrap != null) { s["wrapFront"] = r.Wrap.Front; s["wrapBack"] = r.Wrap.Back; }
            return s;
        }

        // ------------------------------------------------------------------ the live preview

        /// <summary>What the window shows: the SVG, the repeat summary ("12 sections, stretched 2%"), why the band cannot be
        /// drawn (in plain words) and notes from reading the section.</summary>
        internal sealed class Result
        {
            public string Svg;
            public string Summary;
            public string Refusal;
            public readonly List<string> Notes = new List<string>();
            /// <summary>The worked-out strip and pattern (for Show on drawing), or null.</summary>
            public BandGeometry.Strip Strip;
            public BandModel.PatternPlan Plan;
            /// <summary>A wrapped band's layout round the stone (B5 step 8), or null.</summary>
            public BandRing.Layout Wrap;
        }

        /// <summary>
        /// The preview of a band wrapped round the corners (pure; B5 step 8): the faces it goes on laid side by side as if
        /// the stone were unrolled, the end in the middle, each face with its piece of the band. <paramref name="ring"/>: the
        /// face pages read (BandWrap.Read). Never throws.
        /// </summary>
        internal static Result MakeWrap(BandRing.Input ring, BandRecord rec, BandGeometry.Art section, BandGeometry.Art centre)
        {
            var res = new Result();
            try
            {
                if (ring == null || rec?.Wrap == null)
                {
                    res.Refusal = "The tablet's face pages were not found. Import the faces from the Shape Builder first.";
                    res.Svg = Svg(null, null, null, true);
                    return res;
                }
                var why = rec.Refusal();
                BandGeometry.Art art = null;
                if (why == null && rec.Patterned)
                {
                    art = rec.Pattern.Builtin != null ? BandModel.BuiltinArt(rec.Pattern.Builtin, rec.Height) : section;
                    if (art == null)
                        why = rec.Pattern.SectionId == null
                            ? "Design your own section first (Design my own section), or pick a built-in pattern."
                            : "The section's frame is not in the drawing any more. Design the section again.";
                    else { res.Notes.AddRange(art.Notes); if (centre != null) res.Notes.AddRange(centre.Notes); }
                }
                var lay = why == null ? BandRing.Lay(ring, rec, art, centre) : null;
                if (lay != null) { res.Notes.AddRange(lay.Notes); why = lay.Refusal; }
                if (why != null)
                {
                    res.Refusal = why;
                    res.Svg = WrapSvg(ring, null, rec.Raised);
                    return res;
                }
                res.Wrap = lay;
                res.Summary = lay.Summary;
                res.Svg = WrapSvg(ring, lay, rec.Raised);
            }
            catch (Exception ex)
            {
                Log.Write("bands: the wrapped band preview was not worked out: " + ex);
                res.Refusal = "The preview could not be worked out (details in the log).";
                res.Svg = Svg(null, null, null, true);
            }
            return res;
        }

        /// <summary>
        /// A wrapped band as SVG (pure): its faces side by side (or, with no layout, the end face alone), each its own panel
        /// with the band's piece on it cut to that face, as <see cref="Svg"/> draws one face.
        /// </summary>
        internal static string WrapSvg(BandRing.Input ring, BandRing.Layout lay, bool raised)
        {
            var panels = new List<(ShapesLine Outline, IList<(double X, double Y)> Strip, IList<BandRing.Run> Runs)>();
            if (lay?.Parts != null && lay.Parts.Count > 0)
                foreach (var p in lay.Parts)
                {
                    var f = ring.Faces.FirstOrDefault(x => x.Key == p.Part.Key);
                    if (f?.Outline != null) panels.Add((f.Outline, p.Strip, p.Runs));
                }
            else
            {
                var end = ring?.Faces.FirstOrDefault(x => x.Key == ring.EndKey);
                if (end?.Outline != null) panels.Add((end.Outline, null, null));
            }
            if (panels.Count == 0) return Svg(null, null, null, raised);
            const double gap = 0.5;
            double total = panels.Sum(x => x.Outline.Box().R - x.Outline.Box().L) + gap * (panels.Count - 1);
            double hMax = panels.Max(x => x.Outline.Box().T - x.Outline.Box().B);
            double m = Math.Max(0.25, Math.Max(total, hMax) * 0.03);
            double vl = -m, vb = -m, vw = total + 2 * m, vh = hMax + 2 * m;
            var sb = new StringBuilder();
            sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"bwsvg\" role=\"img\" aria-label=\"The band round the stone, its faces laid side by side\" viewBox=\"")
              .Append(F(vl)).Append(' ').Append(F(vb)).Append(' ').Append(F(vw)).Append(' ').Append(F(vh)).Append("\">");
            sb.Append("<g transform=\"matrix(1 0 0 -1 0 ").Append(F(2 * vb + vh)).Append(")\">");
            string color = Grey(BandModel.PatternFinish(raised).K), stripGrey = Grey(BandModel.StripFinish().K);
            double x0 = 0;
            for (int i = 0; i < panels.Count; i++)
            {
                var (outline, strip, runs) = panels[i];
                var (l, b, r, _) = outline.Box();
                sb.Append("<g transform=\"translate(").Append(F(x0 - l)).Append(' ').Append(F(-b)).Append(")\">");
                string stone = PolyData(outline.P, true), sid = "bwStone" + i, tid = "bwStrip" + i;
                sb.Append("<defs><clipPath id=\"").Append(sid).Append("\"><path d=\"").Append(stone).Append("\"/></clipPath>");
                if (strip != null) sb.Append("<clipPath id=\"").Append(tid).Append("\"><path d=\"").Append(PolyData(strip, true)).Append("\"/></clipPath>");
                sb.Append("</defs>");
                sb.Append("<path class=\"bwstone\" d=\"").Append(stone).Append("\" fill=\"#ffffff\"/>");
                if (strip != null)
                {
                    sb.Append("<g clip-path=\"url(#").Append(sid).Append(")\">");
                    sb.Append("<path class=\"bwstrip\" d=\"").Append(PolyData(strip, true)).Append("\" fill=\"").Append(stripGrey).Append("\"/>");
                    if (runs != null && runs.Count > 0)
                    {
                        sb.Append("<g clip-path=\"url(#").Append(tid).Append(")\" class=\"bwpattern\">");
                        int c = 0;
                        foreach (var run in runs)
                        {
                            bool clip = run.Clip != null;
                            if (clip)
                            {
                                var (cx0, cx1) = run.Clip.Value;
                                string cid = "bwCut" + i + "_" + (c++);
                                sb.Append("<clipPath id=\"").Append(cid).Append("\"><rect x=\"").Append(F(cx0)).Append("\" y=\"").Append(F(-1e3)).Append("\" width=\"")
                                  .Append(F(Math.Max(0, cx1 - cx0))).Append("\" height=\"").Append(F(2e3)).Append("\"/></clipPath><g clip-path=\"url(#").Append(cid).Append(")\">");
                            }
                            foreach (var layer in run.Style.Layers)
                            {
                                if (layer.Count == 0) continue;
                                if (run.Style.Filled)
                                {
                                    var closed = layer.Where(x => x.Closed).ToList();
                                    if (closed.Count > 0) sb.Append("<path d=\"").Append(PathData(closed)).Append("\" fill=\"").Append(color).Append("\" fill-rule=\"evenodd\"/>");
                                }
                                if (run.Style.Outline > 0)
                                    sb.Append("<path d=\"").Append(PathData(layer)).Append("\" fill=\"none\" stroke=\"").Append(color)
                                      .Append("\" stroke-width=\"").Append(F(run.Style.Outline)).Append("\" stroke-linejoin=\"round\"/>");
                            }
                            if (clip) sb.Append("</g>");
                        }
                        sb.Append("</g>");
                    }
                    sb.Append("</g>");
                }
                sb.Append("<path class=\"bwedge\" d=\"").Append(stone).Append("\" fill=\"none\" stroke=\"#374151\" stroke-width=\"1\" vector-effect=\"non-scaling-stroke\"/>");
                sb.Append("</g>");
                x0 += (r - l) + gap;
            }
            sb.Append("</g></svg>");
            return sb.ToString();
        }

        /// <summary>
        /// The preview of a band (pure): <paramref name="outline"/> is the stone's outline (inches, y up), <paramref name="rec"/>
        /// the window's band, <paramref name="section"/> and <paramref name="centre"/> the art read from the frames (null when
        /// there is none: a built-in pattern needs none). Never throws: a band that cannot be drawn shows the stone and says
        /// why.
        /// </summary>
        internal static Result Make(ShapesLine outline, BandRecord rec, BandGeometry.Art section, BandGeometry.Art centre)
        {
            var res = new Result();
            try
            {
                if (outline == null || !outline.Closed || outline.P.Count < 3)
                {
                    res.Refusal = "Select the stone the band goes on: the die or tablet, or its face page.";
                    res.Svg = Svg(null, null, null, true);
                    return res;
                }
                if (rec == null) { res.Refusal = "The band has no settings."; res.Svg = Svg(outline, null, null, true); return res; }
                var strip = BandModel.StripFor(rec, outline);
                if (strip.Refusal != null) { res.Refusal = strip.Refusal; res.Svg = Svg(outline, null, null, rec.Raised); return res; }
                res.Strip = strip;
                if (!rec.Patterned) { res.Summary = "Plain band"; res.Svg = Svg(outline, strip, null, rec.Raised); return res; }

                BandGeometry.Art art;
                if (rec.Pattern.Builtin != null) art = BandModel.BuiltinArt(rec.Pattern.Builtin, rec.Height);
                else art = section;
                if (art == null)
                {
                    res.Refusal = rec.Pattern.SectionId == null
                        ? "Design your own section first (Design my own section), or pick a built-in pattern."
                        : "The section's frame is not in the drawing any more. Design the section again.";
                    res.Svg = Svg(outline, strip, null, rec.Raised);
                    return res;
                }
                res.Notes.AddRange(art.Notes);
                if (centre != null) res.Notes.AddRange(centre.Notes);
                var plan = BandModel.Pattern(strip, rec, art, centre);
                if (plan.Refusal != null) { res.Refusal = plan.Refusal; res.Svg = Svg(outline, strip, null, rec.Raised); return res; }
                res.Notes.AddRange(plan.Notes);
                res.Plan = plan;
                res.Summary = plan.Summary;
                res.Svg = Svg(outline, strip, plan, rec.Raised);
            }
            catch (Exception ex)
            {
                Log.Write("bands: the band preview was not worked out: " + ex);
                res.Refusal = "The preview could not be worked out (details in the log).";
                res.Svg = Svg(outline, null, null, true);
            }
            return res;
        }

        /// <summary>A grey for a shop finish key (K 0 white .. 100 black), as the drawing's grayscale shows it (pure).</summary>
        internal static string Grey(int k)
        {
            int v = (int)Math.Round(255 * (1 - Math.Max(0, Math.Min(100, k)) / 100.0));
            return "#" + v.ToString("x2") + v.ToString("x2") + v.ToString("x2");
        }

        /// <summary>
        /// The preview as SVG markup (pure): the stone white with a thin outline, the strip frosted (K10) and cut to the
        /// stone, the pattern in its finish's grey (left standing K30, blasted down K100) cut to the strip. Inches, with y
        /// up as in CorelDRAW (one flip at the top). Numbers are written with a dot whatever the PC's language.
        /// </summary>
        internal static string Svg(ShapesLine outline, BandGeometry.Strip strip, BandModel.PatternPlan plan, bool raised)
        {
            var sb = new StringBuilder();
            if (outline == null || outline.P.Count < 3)
            {
                sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 4\" class=\"bwsvg\" role=\"img\" aria-label=\"No stone\"></svg>");
                return sb.ToString();
            }
            var (l, b, r, t) = outline.Box();
            double w = r - l, h = t - b, m = Math.Max(0.25, Math.Max(w, h) * 0.04);
            double vl = l - m, vb = b - m, vw = w + 2 * m, vh = h + 2 * m;
            sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"bwsvg\" role=\"img\" aria-label=\"The band on the stone\" viewBox=\"")
              .Append(F(vl)).Append(' ').Append(F(vb)).Append(' ').Append(F(vw)).Append(' ').Append(F(vh)).Append("\">");
            // y up: y' = (vb + vb + vh) - y keeps the view box
            sb.Append("<g transform=\"matrix(1 0 0 -1 0 ").Append(F(2 * vb + vh)).Append(")\">");
            string stone = PolyData(outline.P, true);
            sb.Append("<defs><clipPath id=\"bwStone\"><path d=\"").Append(stone).Append("\"/></clipPath>");
            if (strip?.Polygon != null) sb.Append("<clipPath id=\"bwStrip\"><path d=\"").Append(PolyData(strip.Polygon, true)).Append("\"/></clipPath>");
            sb.Append("</defs>");
            sb.Append("<path class=\"bwstone\" d=\"").Append(stone).Append("\" fill=\"#ffffff\"/>");
            if (strip?.Polygon != null)
            {
                sb.Append("<g clip-path=\"url(#bwStone)\">");
                sb.Append("<path class=\"bwstrip\" d=\"").Append(PolyData(strip.Polygon, true)).Append("\" fill=\"").Append(Grey(BandModel.StripFinish().K)).Append("\"/>");
                if (plan != null && plan.Styles.Count > 0)
                {
                    string color = Grey(BandModel.PatternFinish(raised).K);
                    sb.Append("<g clip-path=\"url(#bwStrip)\" class=\"bwpattern\">");
                    foreach (var run in plan.Styles)
                        foreach (var layer in run.Layers)
                        {
                            if (layer.Count == 0) continue;
                            if (run.Filled)
                            {
                                var closed = layer.Where(x => x.Closed).ToList();
                                if (closed.Count > 0) sb.Append("<path d=\"").Append(PathData(closed)).Append("\" fill=\"").Append(color).Append("\" fill-rule=\"evenodd\"/>");
                            }
                            if (run.Outline > 0)
                                sb.Append("<path d=\"").Append(PathData(layer)).Append("\" fill=\"none\" stroke=\"").Append(color)
                                  .Append("\" stroke-width=\"").Append(F(run.Outline)).Append("\" stroke-linejoin=\"round\"/>");
                        }
                    sb.Append("</g>");
                }
                sb.Append("</g>");
            }
            // the stone's edge last, so it is never under the band
            sb.Append("<path class=\"bwedge\" d=\"").Append(stone).Append("\" fill=\"none\" stroke=\"#374151\" stroke-width=\"1\" vector-effect=\"non-scaling-stroke\"/>");
            sb.Append("</g></svg>");
            return sb.ToString();
        }

        /// <summary>A polygon as SVG path data (pure).</summary>
        internal static string PolyData(IList<(double X, double Y)> p, bool closed)
        {
            var sb = new StringBuilder();
            if (p == null || p.Count == 0) return "";
            sb.Append('M').Append(F(p[0].X)).Append(' ').Append(F(p[0].Y));
            for (int i = 1; i < p.Count; i++) sb.Append('L').Append(F(p[i].X)).Append(' ').Append(F(p[i].Y));
            if (closed) sb.Append('Z');
            return sb.ToString();
        }

        /// <summary>Sub-paths (lines and beziers) as SVG path data (pure).</summary>
        internal static string PathData(IEnumerable<BandGeometry.Sub> subs)
        {
            var sb = new StringBuilder();
            foreach (var s in subs)
            {
                if (s.Segs.Count == 0) continue;
                sb.Append('M').Append(F(s.Segs[0].X0)).Append(' ').Append(F(s.Segs[0].Y0));
                foreach (var g in s.Segs)
                {
                    if (g.Curve)
                        sb.Append('C').Append(F(g.C1X)).Append(' ').Append(F(g.C1Y)).Append(' ').Append(F(g.C2X)).Append(' ').Append(F(g.C2Y))
                          .Append(' ').Append(F(g.X1)).Append(' ').Append(F(g.Y1));
                    else sb.Append('L').Append(F(g.X1)).Append(' ').Append(F(g.Y1));
                }
                if (s.Closed) sb.Append('Z');
            }
            return sb.ToString();
        }

        private static string F(double v) =>
            (double.IsNaN(v) || double.IsInfinity(v) ? 0 : Math.Round(v, 4)).ToString("0.####", CultureInfo.InvariantCulture);
    }
}
