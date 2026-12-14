using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks the Band window's pure side (docs\BandBuilder-Plan.md, B5 step 6; 2026-12-14): the window's settings as a band
    /// record and back, the starting settings, and the live preview's SVG. tools\check-build.ps1 runs it. Returns the
    /// failures (empty when all is well). The docker, the selection, Show on drawing and Build are checked inside CorelDRAW.
    /// </summary>
    internal static class BandWindowSelfTest
    {
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            foreach (var part in new Action<Action<bool, string>>[] { Settings, Defaults, Previews, Svgs })
            {
                try { part(Check); }
                catch (Exception ex) { fails.Add(part.Method.Name + " checks threw: " + ex.GetType().Name + ": " + ex.Message); }
            }
            return fails;
        }

        private static ShapesLine Box(double w, double h) => new ShapesLine(new[] { (0.0, 0.0), (w, 0.0), (w, h), (0.0, h) }, true);

        // a serp-ish top: flat shoulders and a raised middle
        private static ShapesLine Serp(double w, double h)
        {
            var p = new List<(double X, double Y)> { (0, 0), (w, 0), (w, h) };
            for (int i = 1; i < 40; i++)
            {
                double x = w - w * i / 40.0;
                p.Add((x, h + 2 * Math.Sin(Math.PI * x / w)));
            }
            p.Add((0, h));
            return new ShapesLine(p, true);
        }

        private static void Settings(Action<bool, string> Check)
        {
            var s = new JObject
            {
                ["place"] = "straight", ["offset"] = 0.75, ["height"] = 2, ["y"] = 10, ["fill"] = "pattern", ["source"] = "own",
                ["builtin"] = "greek-key", ["sectionId"] = "abc", ["centreId"] = "", ["gap"] = 0.25, ["mirror"] = true,
                ["fit"] = "exact", ["finish"] = "sunk", ["sectionLength"] = 4
            };
            var r = BandPreview.RecordFrom(s);
            Check(r.Straight && r.Y == 10 && r.Height == 2 && r.Offset == 0.75, "settings: place, y, height and offset are kept");
            Check(r.Patterned && r.Pattern.SectionId == "abc" && r.Pattern.Builtin == null, "settings: own section uses the section id only");
            Check(r.Pattern.CentreId == null, "settings: an empty centre id is none");
            Check(r.Pattern.Fit == "exact" && r.Pattern.Finish == "sunk" && !r.Raised, "settings: fitting and finish are per band (owner 2026-12-14)");
            Check(r.Pattern.Mirror && r.Pattern.Gap == 0.25, "settings: mirror and gap");
            Check(r.Id == null, "settings: a new band has no id until it is drawn");

            s["source"] = "builtin";
            r = BandPreview.RecordFrom(s, null, "id1");
            Check(r.Pattern.Builtin == "greek-key" && r.Pattern.SectionId == null && r.Id == "id1", "settings: a built-in pattern uses its key only");

            s["fill"] = "plain";
            r = BandPreview.RecordFrom(s);
            Check(!r.Patterned && r.Pattern == null, "settings: a plain band keeps no pattern");

            var bad = new JObject { ["place"] = "sideways", ["height"] = "x", ["gap"] = -3, ["fill"] = "pattern", ["fit"] = "odd", ["finish"] = "odd" };
            r = BandPreview.RecordFrom(bad);
            Check(r.Place == "top" && r.Height == BandPreview.DefaultHeight, "settings: unknown words and numbers take the starting values");
            Check(r.Pattern.Gap == 0 && r.Pattern.Fit == "whole" && r.Pattern.Finish == "raised", "settings: a gap below 0 is 0; whole and raised are the defaults");
            var text = new JObject { ["height"] = "2.5", ["fill"] = "plain" };
            Check(BandPreview.RecordFrom(text).Height == 2.5, "settings: a number sent as text is read");

            // a band's record back to the window: the other pattern source and the section length are kept
            var start = new JObject { ["builtin"] = "scroll", ["sectionLength"] = 5, ["sectionId"] = "" };
            var rec = new BandRecord
            {
                Id = "b1", Place = "top", Offset = 1, Height = 1.25, Fill = "pattern",
                Pattern = new BandRecord.PatternRef { SectionId = "sec", CentreId = "cen", Gap = 0.1, Mirror = true, Fit = "exact", Finish = "sunk" }
            };
            var back = BandPreview.SettingsOf(rec, start);
            Check((string)back["source"] == "own" && (string)back["sectionId"] == "sec" && (string)back["builtin"] == "scroll", "settings back: own section, the built-in choice kept");
            Check((double)back["sectionLength"] == 5 && (string)back["centreId"] == "cen", "settings back: section length and centre id");
            Check((string)back["fit"] == "exact" && (string)back["finish"] == "sunk" && (bool)back["mirror"], "settings back: per-band choices");
            Check((string)start["sectionId"] == "", "settings back: the starting settings are not changed");
            var round = BandPreview.RecordFrom(back, null, "b1");
            Check(round.ToJson() == BandRecord.Parse(rec.ToJson()).ToJson(), "settings: record -> window -> record is the same");
        }

        private static void Defaults(Action<bool, string> Check)
        {
            var nums = new Dictionary<string, double> { [BandWindow.HeightKey] = 2, [BandWindow.GapKey] = -1, [BandWindow.OffsetKey] = double.NaN };
            var texts = new Dictionary<string, string> { [BandWindow.PlaceKey] = "straight across", [BandWindow.FinishKey] = BandPreview.Finishes[1], [BandWindow.FitKey] = "nonsense" };
            var d = BandPreview.Defaults(
                (k, f) => nums.TryGetValue(k, out var v) ? v : f,
                (k, f) => texts.TryGetValue(k, out var v) ? v : f,
                (k, f) => k == BandWindow.MirrorKey || f);
            Check((string)d["place"] == "straight", "defaults: a choice is matched whatever its case");
            Check((double)d["height"] == 2 && (double)d["gap"] == 0 && (double)d["offset"] == BandPreview.DefaultOffset, "defaults: numbers, below the least and not a number take the start");
            Check((string)d["finish"] == "sunk" && (string)d["fit"] == "whole" && (bool)d["mirror"], "defaults: finish, an unknown fit and mirror");
            Check((string)d["fill"] == "plain" && BandModel.Builtin((string)d["builtin"]) != null, "defaults: a new band starts plain, with a known built-in pattern picked");
            var thrown = BandPreview.Defaults((k, f) => throw new InvalidOperationException(), (k, f) => throw new InvalidOperationException(), (k, f) => throw new InvalidOperationException());
            Check((double)thrown["height"] == BandPreview.DefaultHeight && (string)thrown["place"] == "top", "defaults: settings that cannot be read take the start");
        }

        private static void Previews(Action<bool, string> Check)
        {
            var stone = Box(24, 18);
            var plain = BandPreview.RecordFrom(new JObject { ["place"] = "top", ["offset"] = 1, ["height"] = 2, ["fill"] = "plain" });
            var p = BandPreview.Make(stone, plain, null, null);
            Check(p.Refusal == null && p.Summary == "Plain band" && p.Strip != null && p.Plan == null, "preview: a plain band");
            Check(p.Svg.StartsWith("<svg") && p.Svg.Contains("class=\"bwstrip\"") && !p.Svg.Contains("bwpattern"), "preview: the plain band's SVG has a strip and no pattern");

            var key = BandPreview.RecordFrom(new JObject { ["place"] = "straight", ["y"] = 6, ["height"] = 2, ["fill"] = "pattern", ["source"] = "builtin", ["builtin"] = "greek-key" });
            p = BandPreview.Make(stone, key, null, null);
            Check(p.Refusal == null && p.Plan != null && p.Plan.Styles.Count > 0, "preview: a built-in pattern needs no frame");
            Check(p.Summary != null && p.Summary.Contains("section"), "preview: the repeat is summed up (" + p.Summary + ")");
            Check(p.Svg.Contains("bwpattern") && p.Svg.Contains("fill=\"" + BandPreview.Grey(BandModel.PatternFinish(true).K) + "\""), "preview: the pattern is drawn in the raised finish's grey");

            var sunk = BandPreview.RecordFrom(new JObject { ["place"] = "straight", ["y"] = 6, ["height"] = 2, ["fill"] = "pattern", ["source"] = "builtin", ["builtin"] = "greek-key", ["finish"] = "sunk" });
            p = BandPreview.Make(stone, sunk, null, null);
            Check(p.Svg.Contains("fill=\"" + BandPreview.Grey(BandModel.PatternFinish(false).K) + "\""), "preview: a sunk pattern is drawn in its own grey");

            var own = BandPreview.RecordFrom(new JObject { ["place"] = "top", ["offset"] = 1, ["height"] = 2, ["fill"] = "pattern", ["source"] = "own", ["sectionId"] = "" });
            p = BandPreview.Make(stone, own, null, null);
            Check(p.Refusal != null && p.Refusal.Contains("own section"), "preview: own section with no frame yet says to design it");
            own = BandPreview.RecordFrom(new JObject { ["place"] = "top", ["offset"] = 1, ["height"] = 2, ["fill"] = "pattern", ["source"] = "own", ["sectionId"] = "gone" });
            p = BandPreview.Make(stone, own, null, null);
            Check(p.Refusal != null && p.Refusal.Contains("not in the drawing"), "preview: a missing frame is said");
            Check(p.Svg.Contains("bwstrip"), "preview: the strip still shows when the section is missing");

            var art = new BandGeometry.Art { W = 3, H = 2 };
            var item = new BandGeometry.ArtItem { Style = "f:#000000|o:none", Filled = true };
            var sq = new BandGeometry.Sub { Closed = true };
            sq.Segs.Add(BandGeometry.Seg.Line(0.5, 0.5, 2.5, 0.5));
            sq.Segs.Add(BandGeometry.Seg.Line(2.5, 0.5, 2.5, 1.5));
            sq.Segs.Add(BandGeometry.Seg.Bezier(2.5, 1.5, 2, 2, 1, 2, 0.5, 1.5));
            sq.Segs.Add(BandGeometry.Seg.Line(0.5, 1.5, 0.5, 0.5));
            item.Subs.Add(sq);
            art.Items.Add(item);
            art.Notes.Add("A shape with no fill and no outline was left out.");
            own = BandPreview.RecordFrom(new JObject { ["place"] = "top", ["offset"] = 1, ["height"] = 2, ["fill"] = "pattern", ["source"] = "own", ["sectionId"] = "sec" });
            p = BandPreview.Make(Serp(24, 18), own, art, null);
            Check(p.Refusal == null && p.Plan != null && p.Plan.Tiles.Count == 8, "preview: a drawn section along a serp top (" + (p.Plan?.Tiles.Count ?? 0) + " sections)");
            Check(p.Svg.Contains("C") && p.Notes.Contains("A shape with no fill and no outline was left out."), "preview: curves are kept as beziers, and the section's notes are passed on");

            var empty = new BandGeometry.Art { W = 3, H = 2 };
            p = BandPreview.Make(stone, own, empty, null);
            Check(p.Refusal != null && p.Refusal.Contains("empty"), "preview: an empty section is said");

            p = BandPreview.Make(stone, BandPreview.RecordFrom(new JObject { ["height"] = 0, ["fill"] = "plain" }), null, null);
            Check(p.Refusal != null && p.Svg.Contains("bwstone") && !p.Svg.Contains("bwstrip"), "preview: a band 0 high is refused and the stone still shows");
            p = BandPreview.Make(null, plain, null, null);
            Check(p.Refusal != null && p.Svg.StartsWith("<svg"), "preview: no stone says to select one");
            var open = new ShapesLine(new[] { (0.0, 0.0), (5.0, 0.0), (5.0, 5.0) }, false);
            Check(BandPreview.Make(open, plain, null, null).Refusal != null, "preview: an open outline is not a stone");
        }

        private static void Svgs(Action<bool, string> Check)
        {
            var was = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                var key = BandPreview.RecordFrom(new JObject { ["place"] = "top", ["offset"] = 0.5, ["height"] = 1.5, ["fill"] = "pattern", ["source"] = "builtin", ["builtin"] = "scroll" });
                var p = BandPreview.Make(Serp(30.5, 20.25), key, null, null);
                Check(p.Refusal == null, "svg: a scroll band on a serp is drawn");
                Check(!p.Svg.Contains(","), "svg: numbers are written with a dot on a PC that writes decimal commas");
            }
            finally { Thread.CurrentThread.CurrentCulture = was; }

            Check(BandPreview.Grey(0) == "#ffffff" && BandPreview.Grey(100) == "#000000" && BandPreview.Grey(10) == "#e6e6e6", "svg: finish greys");
            Check(BandPreview.Grey(-5) == "#ffffff" && BandPreview.Grey(300) == "#000000", "svg: greys out of range are held to white and black");
            Check(BandPreview.PolyData(new[] { (0.0, 0.0), (1.5, 0.0), (1.5, 2.0) }, true) == "M0 0L1.5 0L1.5 2Z", "svg: polygon path data");
            var sub = new BandGeometry.Sub();
            sub.Segs.Add(BandGeometry.Seg.Bezier(0, 0, 1, 1, 2, 1, 3, 0));
            Check(BandPreview.PathData(new[] { sub }) == "M0 0C1 1 2 1 3 0", "svg: an open bezier's path data");
            Check(BandPreview.PathData(new[] { new BandGeometry.Sub() }) == "", "svg: an empty sub-path writes nothing");

            var stone = Box(20, 10);
            var svg = BandPreview.Svg(stone, null, null, true);
            Check(svg.Contains("viewBox=\"-0.8 -0.8 21.6 11.6\""), "svg: the view is the stone plus a margin (" + svg.Substring(0, Math.Min(svg.Length, 160)) + ")");
            Check(svg.Contains("matrix(1 0 0 -1 0 10)"), "svg: y up, flipped about the view's middle");
            Check(svg.IndexOf("bwedge", StringComparison.Ordinal) > svg.IndexOf("bwstone", StringComparison.Ordinal), "svg: the stone's edge is drawn last");
        }
    }
}
