using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks the band builder's record, keys and pattern layout (docs\BandBuilder-Plan.md, B5 steps 2 and 5; 2026-12-14),
    /// all pure: tools\check-build.ps1 runs it. Returns the failures (empty when all is well). What only CorelDRAW can do
    /// (the welds, the cut to the outline, converting a line to a shape) is checked inside CorelDRAW.
    /// </summary>
    internal static class BandModelSelfTest
    {
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            foreach (var part in new Action<Action<bool, string>>[] { Records, Keys, Layering, Builtins, Patterns, FrameHeight })
            {
                try { part(Check); }
                catch (Exception ex) { fails.Add(part.Method.Name + " checks threw: " + ex.GetType().Name + ": " + ex.Message); }
            }
            return fails;
        }

        private static bool N(double a, double b, double eps) => Math.Abs(a - b) <= eps;

        private static ShapesLine Box(double w, double h) => new ShapesLine(new[] { (0.0, 0.0), (w, 0.0), (w, h), (0.0, h) }, true);

        private static BandGeometry.Sub Rect(double x0, double y0, double x1, double y1)
        {
            var s = new BandGeometry.Sub { Closed = true };
            s.Segs.Add(BandGeometry.Seg.Line(x0, y0, x1, y0));
            s.Segs.Add(BandGeometry.Seg.Line(x1, y0, x1, y1));
            s.Segs.Add(BandGeometry.Seg.Line(x1, y1, x0, y1));
            s.Segs.Add(BandGeometry.Seg.Line(x0, y1, x0, y0));
            return s;
        }

        // a section 3 long by 1.5 high: a leaf (filled, no line) in the middle and a stem that runs on past both ends
        private static BandGeometry.Art Section()
        {
            var art = new BandGeometry.Art { W = 3, H = 1.5 };
            var leaf = new BandGeometry.ArtItem { Style = BandGeometry.StyleKey("#000000", 0, null), Filled = true };
            leaf.Subs.Add(Rect(1, 0.5, 2, 1));
            var stem = new BandGeometry.ArtItem { Style = BandGeometry.StyleKey("#336633", 0, null), Filled = true };
            stem.Subs.Add(Rect(-0.1, 0.2, 3.1, 0.3));
            art.Items.Add(leaf);
            art.Items.Add(stem);
            return art;
        }

        // ------------------------------------------------------------------ the record

        private static void Records(Action<bool, string> Check)
        {
            var r = new BandRecord
            {
                Id = BandRecord.NewId(), Place = "straight", Y = 4, Height = 1.5, Fill = "pattern",
                Piece = new BandRecord.PieceRef { Stone = "s1", PieceId = "p2", PartId = "p2-wingL" },
                Pattern = new BandRecord.PatternRef { SectionId = "abc", Gap = 0.25, Mirror = true, Fit = "exact", Finish = "sunk" }
            };
            var json = r.ToJson();
            var back = BandRecord.Parse(json);
            Check(back != null && back.Id == r.Id && back.Straight && N(back.Y, 4, 1e-12) && N(back.Height, 1.5, 1e-12), "record: round trip of place and size");
            Check(back?.Pattern != null && back.Pattern.SectionId == "abc" && back.Pattern.Mirror && back.Pattern.Fit == "exact" && !back.Raised && N(back.Pattern.Gap, 0.25, 1e-12), "record: round trip of the pattern (exact fit, sunk finish: per band, owner 2026-12-14)");
            Check(back?.Piece != null && back.Piece.Stone == "s1" && back.Piece.PieceId == "p2" && back.Piece.PartId == "p2-wingL" && back.Piece.FaceKey == null, "record: round trip of the piece");
            var o = JObject.Parse(json);
            Check(o["v"] != null && (int)o["v"] == 1 && (string)o["pattern"]["patternFinish"] == "sunk" && (string)o["place"] == "straight", "record: plan B2 names (v, place, patternFinish)");
            Check(json.IndexOf("nameGap", StringComparison.OrdinalIgnoreCase) < 0 && json.IndexOf("name", StringComparison.OrdinalIgnoreCase) < 0, "record: no name gap (owner, 2026-12-14: the name is not part of the band builder)");
            Check(o["wrap"] == null && o["piece"]["faceKey"] == null, "record: empty parts are left out");

            var odd = BandRecord.Parse("{\"id\":\"x\",\"place\":\"sideways\",\"fill\":\"lace\",\"height\":1,\"pattern\":{\"fit\":\"squash\",\"patternFinish\":\"gold\",\"builtin\":\" \"}}");
            Check(odd != null && odd.Place == "top" && odd.Fill == "plain" && odd.Pattern.Fit == "whole" && odd.Raised && odd.Pattern.Builtin == null && odd.Part == "main", "record: unknown words take the defaults (top, plain, whole, raised)");
            Check(BandRecord.Parse("{\"height\":1}") == null && BandRecord.Parse("not json") == null && BandRecord.Parse(null) == null, "record: no id or bad JSON reads as none");
            Check(new BandRecord { Id = "a" }.Patterned == false && new BandRecord { Id = "a" }.Raised, "record: a new band is plain, its pattern raised by default (plan part A step 7)");

            Check(new BandRecord { Id = "a", Height = 0 }.Refusal() != null, "refusal: no height");
            Check(new BandRecord { Id = "a", Height = 1, Offset = -1 }.Refusal() != null, "refusal: offset below 0");
            Check(new BandRecord { Id = "a", Height = 1, Place = "straight", Y = -1 }.Refusal() != null, "refusal: below the stone");
            Check(new BandRecord { Id = "a", Height = 1, Fill = "pattern", Pattern = new BandRecord.PatternRef() }.Refusal() != null, "refusal: a pattern band with no pattern");
            Check(new BandRecord { Id = "a", Height = 1, Fill = "pattern", Pattern = new BandRecord.PatternRef { Builtin = "nope" } }.Refusal() != null, "refusal: an unknown built-in");
            Check(new BandRecord { Id = "a", Height = 1, Fill = "pattern", Pattern = new BandRecord.PatternRef { Builtin = "greek-key" } }.Refusal() == null, "refusal: none for a built-in pattern");
            Check(new BandRecord { Id = "a", Height = 1 }.Refusal() == null, "refusal: none for a plain band");

            var strip = BandModel.StripFor(new BandRecord { Id = "a", Place = "straight", Y = 4, Height = 2 }, Box(24, 20));
            Check(strip.Refusal == null && N(strip.Length, 24, 1e-6) && N(strip.Middle.P[0].Y, 5, 1e-9), "strip: straight at 4 up, 2 high on a 24 wide stone");
            var top = BandModel.StripFor(new BandRecord { Id = "a", Offset = 1, Height = 2 }, Box(24, 20));
            Check(top.Refusal == null && N(top.Middle.P[0].Y, 18, 1e-6), "strip: along a flat top, 1 down and 2 high");
            Check(BandModel.StripFor(new BandRecord { Id = "a", Height = 0 }, Box(24, 20)).Refusal != null, "strip: the record's refusal is passed on");

            var raised = BandModel.PatternFinish(true);
            var sunk = BandModel.PatternFinish(false);
            Check(raised.K == 30 && raised.Engrave == EngravingTypes.PolishInPanel, "finish: raised pattern is K30 Polish letter in panel (plan B3; not Square raised)");
            Check(sunk.K == 100 && sunk.Engrave == EngravingTypes.DoubleSinkage, "finish: sunk pattern is K100 Double sinkage (below the band floor)");
            var sf = BandModel.StripFinish();
            Check(sf.K == 10 && sf.Engrave == EngravingTypes.SunkPanel, "finish: the strip is K10 frost, Sunk panel");
        }

        // ------------------------------------------------------------------ keys and ids

        private static void Keys(Action<bool, string> Check)
        {
            Check(BandKeys.PieceKeyOf(JObject.Parse("{\"stone\":\"s\",\"part\":\"Tablet\"}")) == "s|main", "key: a single stone's piece is main");
            Check(BandKeys.PieceKeyOf(JObject.Parse("{\"stone\":\"s\",\"partId\":\"p2-wingL\"}")) == "s|p2", "key: a wing belongs to its piece");
            Check(BandKeys.PieceKeyOf(JObject.Parse("{\"stone\":\"s\",\"pieceId\":\"p3\",\"partId\":\"p2\"}")) == "s|p3", "key: the piece id first");
            Check(BandKeys.PieceKeyOf(JObject.Parse("{\"stone\":\"s\",\"partId\":\"p2\",\"view\":\"end\"}")) == null, "key: an end view is no piece");
            Check(BandKeys.PieceKeyOf(JObject.Parse("{\"stone\":\"s\",\"partId\":\"p2\",\"preview\":true}")) == null, "key: a preview is no piece");
            Check(BandKeys.PieceKeyOf(null) == null && BandKeys.PieceKeyOf(JObject.Parse("{\"part\":\"x\"}")) == null, "key: no tag, no stone");
            Check(PaintPacket.PieceKeyOf(JObject.Parse("{\"stone\":\"s\",\"partId\":\"p2-wingL\"}")) == "s|p2", "key: PaintPacket uses the same key");
            var rf = BandKeys.RefOf(JObject.Parse("{\"stone\":\"s\",\"partId\":\"p2-wingL\"}"));
            Check(rf != null && rf.Stone == "s" && rf.PieceId == "p2" && rf.PartId == "p2-wingL", "key: a part's reference");

            var pv = BandModel.PartValue(BandModel.PatternRole, "abc");
            var (role, id) = BandModel.ReadPart(pv);
            Check(role == "pattern" && id == "abc", "part tag: round trip");
            Check(BandModel.ReadPart(null).Role == null && BandModel.ReadPart("strip").Role == null && BandModel.ReadPart("strip ").Id == null, "part tag: bad values read as none");

            var d = BandModel.Duplicates(new[] { "a", "b", "a", "c", "a", null, "b" });
            Check(d.SequenceEqual(new[] { 2, 4, 6 }), "ids: every copy after the first needs a new id (a pasted band)");
            var k = BandModel.Duplicates(new[] { "a", "b", "a" }, 2);
            Check(k.SequenceEqual(new[] { 0 }), "ids: the band kept keeps its id, the other copy is listed");
            Check(BandModel.Duplicates(new[] { "a", "b" }).Count == 0, "ids: no copies, none listed");
        }

        // ------------------------------------------------------------------ layers that never overlap

        private static void Layering(Action<bool, string> Check)
        {
            // ten sections in a row that touch end to end (a running Greek key): two layers, alternate sections
            var row = Enumerable.Range(0, 10).Select(i => new List<BandGeometry.Sub> { Rect(i * 2, 0, i * 2 + 2, 1) }).ToList();
            var layers = BandModel.Layers(row);
            Check(layers.Count == 2, "layers: touching sections take two layers (they are then welded: no seam), got " + layers.Count);
            Check(layers.Sum(l => l.Count) == 10, "layers: every piece is in one layer");
            Check(layers.All(NoOverlap), "layers: no two pieces in one layer meet");

            // apart (a gap between sections): one layer, no weld needed
            var apart = Enumerable.Range(0, 10).Select(i => new List<BandGeometry.Sub> { Rect(i * 3, 0, i * 3 + 2, 1) }).ToList();
            Check(BandModel.Layers(apart).Count == 1, "layers: sections with gaps share one layer");
            // within the stroke's width they meet
            Check(BandModel.Layers(apart, 1.5).Count == 2, "layers: pieces closer than a line's width are kept apart");

            // art that runs on a long way into the next sections (a long vine): more layers, still none overlapping
            var vine = Enumerable.Range(0, 12).Select(i => new List<BandGeometry.Sub> { Rect(i * 1.0 - 1.2, 0, i * 1.0 + 2.2, 1) }).ToList();
            var vl = BandModel.Layers(vine);
            Check(vl.Count >= 4 && vl.All(NoOverlap) && vl.Sum(l => l.Count) == 12, "layers: a long vine overlapping 3 neighbours each side, " + vl.Count + " layers");

            // two shapes of one style stacked in a section (not touching): one layer
            var stacked = new List<List<BandGeometry.Sub>> { new List<BandGeometry.Sub> { Rect(0, 0, 1, 1) }, new List<BandGeometry.Sub> { Rect(0, 2, 1, 3) } };
            Check(BandModel.Layers(stacked).Count == 1, "layers: shapes above each other that do not meet share a layer");
            Check(BandModel.Layers(new List<List<BandGeometry.Sub>>()).Count == 0, "layers: none for no pieces");

            var bez = new BandGeometry.Sub();
            bez.Segs.Add(BandGeometry.Seg.Bezier(0, 0, 0, 5, 1, 5, 1, 0));
            var bb = BandModel.BoxOf(new[] { bez });
            Check(N(bb.T, 5, 1e-12) && N(bb.R, 1, 1e-12), "layers: a box takes bezier handles in (never too small)");
        }

        private static bool NoOverlap(List<BandGeometry.Sub> layer)
        {
            var boxes = layer.Select(s => BandModel.BoxOf(new[] { s })).ToList();
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                    if (BandModel.Meet(boxes[i], boxes[j], 1e-3)) return false;
            return true;
        }

        // ------------------------------------------------------------------ built-in patterns

        private static void Builtins(Action<bool, string> Check)
        {
            Check(BandModel.Builtins.Any() && BandModel.Builtins.All(p => !p.Continuous), "built-ins: repeats only (ogee and scotia are a proof look)");
            Check(BandModel.Builtin("ogee") == null && BandModel.Builtin("GREEK-KEY") != null, "built-ins: by key, any case");
            var gk = BandModel.BuiltinArt("greek-key", 2);
            Check(gk != null && N(gk.W, 2, 1e-12) && N(gk.H, 2, 1e-12) && gk.Items.Count == 1, "built-ins: Greek key art is square at the band height");
            var subs = gk?.Items[0].Subs;
            Check(subs != null && subs.Count == 1 && subs[0].Closed && subs[0].Segs.Count >= 11, "built-ins: the key is one closed outline");
            var box = BandModel.BoxOf(subs ?? new List<BandGeometry.Sub>());
            Check(N(box.L, 0, 1e-9) && N(box.R, 2, 1e-9) && N(box.B, 0, 1e-9) && N(box.T, 2, 1e-9), "built-ins: the key fills its section");
            var egg = BandModel.BuiltinArt("egg-dart", 1);
            Check(egg != null && egg.Items.Count == 4 && egg.Items.All(i => i.Filled && i.Outline == 0) && egg.Items.Select(i => i.Style).Distinct().Count() == 4, "built-ins: egg-and-dart's four parts are four styles, no lines");
            Check(egg != null && egg.Items.Any(i => i.Subs.Any(s => s.Segs.Any(g => g.Curve))), "built-ins: curves stay curves");
            Check(BandModel.BuiltinArt("scroll", 1)?.Items[0].Subs.Count == 3, "built-ins: the scroll's eye is its own sub-paths (a hole)");
            Check(BandModel.BuiltinArt("nope", 1) == null && BandModel.BuiltinArt("dentil", 0) == null, "built-ins: unknown key or no height");
        }

        // ------------------------------------------------------------------ the pattern of a band

        // band builder review, 2026-12-14: a section frame not as high as the band is stretched to it, and the window says so
        private static void FrameHeight(Action<bool, string> Check)
        {
            Check(BandModel.FrameNote(1.5, 2) == "The section frame is 1.5 in high; the section is stretched to the 2 in band.", "frame note: stretched (" + BandModel.FrameNote(1.5, 2) + ")");
            Check(BandModel.FrameNote(3, 2) == "The section frame is 3 in high; the section is squeezed to the 2 in band.", "frame note: squeezed");
            Check(BandModel.FrameNote(2, 2) == null && BandModel.FrameNote(2.004, 2) == null && BandModel.FrameNote(0, 2) == null, "frame note: none when they match");
            var strip = BandModel.StripFor(new BandRecord { Id = "f", Place = "straight", Y = 4, Height = 2 }, new ShapesLine(new[] { (0.0, 0.0), (24.0, 0.0), (24.0, 20.0), (0.0, 20.0) }, true));
            var art = new BandGeometry.Art { W = 3, H = 1.5 };
            var item = new BandGeometry.ArtItem { Style = BandGeometry.StyleKey("#000000", 0, null), Filled = true };
            var sub = new BandGeometry.Sub { Closed = true };
            sub.Segs.Add(BandGeometry.Seg.Line(0.5, 0.5, 2.5, 0.5)); sub.Segs.Add(BandGeometry.Seg.Line(2.5, 0.5, 2.5, 1)); sub.Segs.Add(BandGeometry.Seg.Line(2.5, 1, 0.5, 0.5));
            item.Subs.Add(sub); art.Items.Add(item);
            var rec = new BandRecord { Id = "f", Place = "straight", Y = 4, Height = 2, Fill = "pattern", Pattern = new BandRecord.PatternRef { SectionId = "s" } };
            var plan = BandModel.Pattern(strip, rec, art, null);
            Check(plan.Refusal == null && plan.Notes.Contains("The section frame is 1.5 in high; the section is stretched to the 2 in band."), "a 1.5 in frame on a 2 in band: the plan says so (" + plan.Refusal + ")");
            art.H = 2;
            Check(BandModel.Pattern(strip, rec, art, null).Notes.Count == 0, "a frame as high as the band: no note");
        }

        private static void Patterns(Action<bool, string> Check)
        {
            var stone = Box(24, 20);
            var rec = new BandRecord
            {
                Id = "a", Place = "straight", Y = 4, Height = 1.5, Fill = "pattern",
                Pattern = new BandRecord.PatternRef { SectionId = "s" }
            };
            var strip = BandModel.StripFor(rec, stone);
            var art = Section();
            var plan = BandModel.Pattern(strip, rec, art, null);
            Check(plan.Refusal == null && plan.Tiles.Count == 8 && plan.Summary == "8 sections, exact fit", "pattern: 8 sections of 3 on a 24 band, got " + plan.Summary);
            Check(plan.Styles.Count == 2 && plan.Styles.All(s => s.Pieces == 8), "pattern: two styles, a piece per section each");
            var leaf = plan.Styles.FirstOrDefault(s => s.Style.Contains("#000000"));
            var stem = plan.Styles.FirstOrDefault(s => s.Style.Contains("#336633"));
            Check(leaf != null && leaf.Layers.Count == 1, "pattern: leaves apart share one layer");
            Check(stem != null && stem.Layers.Count == 2, "pattern: the stem runs on into the next section: two layers to weld (no seam)");
            Check(plan.Styles.All(s => s.Layers.All(NoOverlap)), "pattern: no layer has pieces that meet");
            // on a straight band the art is placed exactly: the leaf of the first section from x 1 to 2, y 4.5 to 5
            var lb = leaf == null ? default : BandModel.BoxOf(leaf.Layers[0].Take(1));
            Check(leaf != null && N(lb.L, 1, 1e-6) && N(lb.R, 2, 1e-6) && N(lb.B, 4.5, 1e-6) && N(lb.T, 5, 1e-6), "pattern: a straight band places the section exactly (" + lb + ")");
            Check(plan.Styles.SelectMany(s => s.Layers).SelectMany(l => l).SelectMany(s => s.Segs).All(g => !g.Curve), "pattern: a straight band keeps lines as lines");

            // the band height differs from the frame: the art is stretched across the band
            var tall = new BandRecord { Id = "a", Place = "straight", Y = 4, Height = 3, Fill = "pattern", Pattern = new BandRecord.PatternRef { SectionId = "s" } };
            var tp = BandModel.Pattern(BandModel.StripFor(tall, stone), tall, art, null);
            var tl = BandModel.BoxOf(tp.Styles.First(s => s.Style.Contains("#000000")).Layers[0].Take(1));
            Check(N(tl.B, 5, 1e-6) && N(tl.T, 6, 1e-6), "pattern: the section is stretched to the band's height");

            // stretched to fit whole: 25 wide stone, 8 sections stretched 4.2%
            var wide = BandModel.Pattern(BandModel.StripFor(rec, Box(25, 20)), rec, art, null);
            Check(wide.Tiles.Count == 8 && wide.Summary == "8 sections, stretched 4.2%", "pattern: whole sections stretched (" + wide.Summary + ")");
            // exact size, ends cut
            var exact = new BandRecord { Id = "a", Place = "straight", Y = 4, Height = 1.5, Fill = "pattern", Pattern = new BandRecord.PatternRef { SectionId = "s", Fit = "exact" } };
            var ex = BandModel.Pattern(BandModel.StripFor(exact, Box(25, 20)), exact, art, null);
            Check(ex.Refusal == null && ex.Summary == "9 sections, exact size, ends cut", "pattern: exact size, ends cut (" + ex.Summary + ")");

            // mirror and centre piece
            var centre = new BandGeometry.Art { W = 2, H = 1.5 };
            var cross = new BandGeometry.ArtItem { Style = BandGeometry.StyleKey("#990000", 0, null), Filled = true };
            cross.Subs.Add(Rect(0.8, 0, 1.2, 1.5));
            centre.Items.Add(cross);
            var mc = new BandRecord { Id = "a", Place = "straight", Y = 4, Height = 1.5, Fill = "pattern", Pattern = new BandRecord.PatternRef { SectionId = "s", CentreId = "c", Mirror = true } };
            var mp = BandModel.Pattern(BandModel.StripFor(mc, stone), mc, art, centre);
            var cr = mp.Styles.FirstOrDefault(s => s.Style.Contains("#990000"));
            Check(mp.Refusal == null && cr != null && cr.Pieces == 1, "pattern: the centre piece is placed once");
            var cb = cr == null ? default : BandModel.BoxOf(cr.Layers[0]);
            Check(cr != null && N(cb.L, 11.8, 1e-6) && N(cb.R, 12.2, 1e-6), "pattern: the centre piece sits in the middle of the band");
            Check(mp.Tiles.Tiles.Count(t => t.Mirrored) == mp.Tiles.Count / 2, "pattern: the left half is mirrored");
            var ml = mp.Styles.First(s => s.Style.Contains("#000000"));
            var lefts = ml.Layers.SelectMany(l => l).Select(s => BandModel.BoxOf(new[] { s })).Where(b => b.R < 12).OrderBy(b => b.L).ToList();
            var rights = ml.Layers.SelectMany(l => l).Select(s => BandModel.BoxOf(new[] { s })).Where(b => b.L > 12).OrderByDescending(b => b.R).ToList();
            Check(lefts.Count == rights.Count && lefts.Count > 0 && lefts.Zip(rights, (a, b) => N(a.L, 24 - b.R, 1e-6)).All(x => x), "pattern: mirrored halves are mirror images about the middle");

            // a band along a curved top bends the art (lines become curves), and it stays round the middle line
            var serp = new List<(double, double)> { (24, 0), (0, 0) };
            for (int i = 0; i <= 400; i++) { double x = 24.0 * i / 400; serp.Add((x, 18 + 4 * Math.Sin(Math.PI * x / 24))); }
            var topRec = new BandRecord { Id = "a", Offset = 1, Height = 1.5, Fill = "pattern", Pattern = new BandRecord.PatternRef { SectionId = "s" } };
            var ts = BandModel.StripFor(topRec, new ShapesLine(serp, true));
            var tpl = BandModel.Pattern(ts, topRec, art, null);
            Check(tpl.Refusal == null && ts.Bends && tpl.Styles.SelectMany(s => s.Layers).SelectMany(l => l).SelectMany(s => s.Segs).Any(g => g.Curve), "pattern: a curved band bends the section");
            Check(tpl.Styles.All(s => s.Layers.All(NoOverlap)), "pattern: a curved band's layers never overlap");

            // built-in Greek key: the turns touch end to end and are welded (two layers)
            var gk = new BandRecord { Id = "a", Place = "straight", Y = 4, Height = 1.5, Fill = "pattern", Pattern = new BandRecord.PatternRef { Builtin = "greek-key" } };
            var gp = BandModel.Pattern(BandModel.StripFor(gk, stone), gk, BandModel.BuiltinArt("greek-key", 1.5), null);
            Check(gp.Refusal == null && gp.Tiles.Count == 16 && gp.Styles.Count == 1 && gp.Styles[0].Layers.Count == 2, "pattern: a running Greek key is 16 turns in two layers (" + gp.Summary + ")");

            // refusals
            Check(BandModel.Pattern(strip, rec, new BandGeometry.Art { W = 3, H = 1.5 }, null).Refusal != null, "pattern: an empty section is refused");
            Check(BandModel.Pattern(new BandGeometry.Strip { Refusal = "x" }, rec, art, null).Refusal == "x", "pattern: the strip's refusal is passed on");
            var big = new BandGeometry.Art { W = 60, H = 1.5 };
            big.Items.Add(art.Items[0]);
            Check(BandModel.Pattern(strip, rec, big, null).Refusal != null, "pattern: a section far longer than the band is refused");
        }
    }
}
