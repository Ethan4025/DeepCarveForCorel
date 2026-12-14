using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks of the emblem rules without CorelDRAW (tools\check-build.ps1 runs <see cref="SelfTest"/>; emblem plan
    /// section 11, round 1, 2026-12-09): the tag values, the "what counts as one emblem" rule (owner Q2: built panels count
    /// without a mark), the open-line rule (owner Q8) and the words of Mark as emblem. Writes nothing anywhere.
    /// Later rounds add their checks here (order tag, clusters, clipping, paint packet ...).
    /// </summary>
    internal static class EmblemSelfTest
    {
        internal static List<string> SelfTest()
        {
            var bad = new List<string>();
            void Check(bool ok, string what) { if (!ok) bad.Add(what); }
            try { Values(Check); } catch (Exception ex) { bad.Add("tag values: " + ex.Message); }
            try { Grouping(Check); } catch (Exception ex) { bad.Add("members: " + ex.Message); }
            try { OpenLines(Check); } catch (Exception ex) { bad.Add("open lines: " + ex.Message); }
            try { MarkWords(Check); } catch (Exception ex) { bad.Add("mark words: " + ex.Message); }
            // round 2 (2026-12-09): Compound / Uncompound rules (build spec 11.3)
            try { SortOrder(Check); } catch (Exception ex) { bad.Add("sort: " + ex.Message); }
            try { Touching(Check); } catch (Exception ex) { bad.Add("clusters: " + ex.Message); }
            try { OrderTag(Check); } catch (Exception ex) { bad.Add("order tag: " + ex.Message); }
            try { Anchors(Check); } catch (Exception ex) { bad.Add("anchors: " + ex.Message); }
            try { WindowBlock(Check); } catch (Exception ex) { bad.Add("window block: " + ex.Message); }
            // round 3 (2026-12-09): line cutting and edge sorting on plain numbers (build spec 11.4)
            try { Clipping(Check); } catch (Exception ex) { bad.Add("clipping: " + ex.Message); }
            try { EdgeSorting(Check); } catch (Exception ex) { bad.Add("edge sorting: " + ex.Message); }
            // round 4 (2026-12-09): the size question, the server fault retry and the Uncompound question (build spec 11.5)
            try { Polish(Check); } catch (Exception ex) { bad.Add("round 4 checks: " + ex.Message); }
            // round 5 (2026-12-09): paint, which stone, the plot key and the paint packet (build spec 11.6)
            try { Paint(Check); } catch (Exception ex) { bad.Add("round 5 paint: " + ex.Message); }
            try { StoneAndPacket(Check); } catch (Exception ex) { bad.Add("round 5 stone and packet: " + ex.Message); }
            // round 6 (2026-12-09): panel rebuild values, older panels, the sunk panel shadow (build spec 11.7)
            try { PanelRebuild(Check); } catch (Exception ex) { bad.Add("round 6 panel rebuild: " + ex.Message); }
            return bad;
        }

        private static void Values(Action<bool, string> check)
        {
            check(Emblems.IsEmblemValue("1"), "\"1\" is a marked emblem");
            foreach (var v in new[] { null, "", "0", " 1", "1 ", "set", "original", "part", "yes", "true" })
                check(!Emblems.IsEmblemValue(v), "\"" + (v ?? "null") + "\" is not a marked emblem");
            check(Emblems.IsSetValue("set") && !Emblems.IsSetValue("Set") && !Emblems.IsSetValue(null) && !Emblems.IsSetValue("1"), "set value");
            check(Emblems.IsOriginalValue("original") && !Emblems.IsOriginalValue("originals") && !Emblems.IsOriginalValue(null), "original value");
            check(Emblems.IsPartValue("part") && !Emblems.IsPartValue("parts") && !Emblems.IsPartValue(null), "part value");
            check(Emblems.Tag == "DeepCarveEmblem", "tag name");
        }

        private static string Show(List<List<int>> g) => string.Join(" ", g.Select(m => "[" + string.Join(",", m) + "]"));

        private static void Grouping(Action<bool, string> check)
        {
            Emblems.Row R(int id, string mark, string panel = null) => new Emblems.Row(id, mark, panel);

            // nothing, and unmarked shapes only
            check(Emblems.Group(null).Count == 0, "no rows: no members");
            check(Emblems.Group(new[] { R(0, null), R(1, "0"), R(2, "set"), R(3, "original"), R(4, "part") }).Count == 0,
                  "unmarked, set, original and part rows are not members");

            // two marked shapes: two members, in selection order
            var g = Emblems.Group(new[] { R(0, "1"), R(1, null), R(2, "1") });
            check(Show(g) == "[0] [2]", "two marked shapes: " + Show(g));

            // a built panel (frost panel, two rings, outline) is ONE member with no mark (owner Q2)
            g = Emblems.Group(new[] { R(0, null, "p1"), R(1, null, "p1"), R(2, null, "p1"), R(3, null, "p1") });
            check(Show(g) == "[0,1,2,3]", "built panel pieces are one member: " + Show(g));

            // a panel, a rose and a second panel; the panels' pieces are not next to each other in the list
            g = Emblems.Group(new[] { R(0, null, "pA"), R(1, "1"), R(2, null, "pB"), R(3, null, "pA"), R(4, null, "pB") });
            check(Show(g) == "[0,3] [1] [2,4]", "two panels and a rose: " + Show(g));

            // a panel piece that also carries the mark stays part of its panel, never a second member
            g = Emblems.Group(new[] { R(0, null, "p1"), R(1, "1", "p1") });
            check(Show(g) == "[0,1]", "marked panel piece stays in its panel: " + Show(g));

            // the same row twice is listed once
            g = Emblems.Group(new[] { R(5, null, "p1"), R(5, null, "p1") });
            check(Show(g) == "[5]", "a row seen twice is listed once: " + Show(g));
        }

        private static void OpenLines(Action<bool, string> check)
        {
            var C = Emblems.LeafLine.Closed; var O = Emblems.LeafLine.Open; var N = Emblems.LeafLine.None;
            check(Emblems.HasClosedOutline(new[] { C }), "one closed outline");
            check(Emblems.HasClosedOutline(new[] { O, O, C }), "open lines with one closed outline");
            check(!Emblems.HasClosedOutline(new[] { O, O }), "only open lines are refused (owner Q8)");
            check(!Emblems.HasClosedOutline(new[] { N }), "nothing with a line is refused");
            check(!Emblems.HasClosedOutline(new Emblems.LeafLine[0]), "an empty group is refused");
            check(!Emblems.HasClosedOutline((IEnumerable<Emblems.LeafLine>)null), "null is refused");
            var w = Emblems.OpenWords("Cross");
            check(w.StartsWith("\"Cross\" has no closed outer line", StringComparison.Ordinal) && w.Contains("Close its outline first"), "open-line words name the shape: " + w);
            check(Emblems.OpenWords("  ").StartsWith("This shape has no closed outer line", StringComparison.Ordinal), "open-line words without a name");
            check(Emblems.GraniteWords == "A granite piece can't be an emblem. Leave it out of the selection.", "granite words (build spec 11.2)");
        }

        private static void MarkWords(Action<bool, string> check)
        {
            check(EmblemTools.Words(null, true) == null, "no result: no message");
            check(EmblemTools.Words(new Emblems.MarkResult(), true) == null, "nothing done: no message");
            var w = EmblemTools.Words(new Emblems.MarkResult { Changed = 2 }, true);
            check(w != null && w.StartsWith("2 emblems marked.", StringComparison.Ordinal), "two marked: " + w);
            w = EmblemTools.Words(new Emblems.MarkResult { Changed = 1 }, true);
            check(w != null && w.StartsWith("1 emblem marked.", StringComparison.Ordinal), "one marked: " + w);
            w = EmblemTools.Words(new Emblems.MarkResult { Changed = 1 }, false);
            check(w == "The emblem mark was taken off 1 shape.", "one unmarked: " + w);
            w = EmblemTools.Words(new Emblems.MarkResult { Panels = 1 }, true);
            check(w != null && w.Contains("counts as an emblem without a mark"), "built panel left as it is: " + w);
            w = EmblemTools.Words(new Emblems.MarkResult { Already = 3 }, true);
            check(w == "3 shapes were already marked as emblems.", "already marked: " + w);
            foreach (var t in new[] { EmblemTools.Words(new Emblems.MarkResult { Changed = 1, Already = 1, Panels = 1, Sets = 1 }, true),
                                      EmblemTools.Words(new Emblems.MarkResult { Changed = 1, Already = 1, Panels = 1, Sets = 1 }, false) })
                check(t != null && t.Split(new[] { "\n\n" }, StringSplitOptions.None).Length == 4, "one line per kind of result: " + t);
        }

        // ------------------------------------------------------------------ round 2 (2026-12-09)

        private static string Ints(IEnumerable<int> list) => string.Join(",", list);

        private static void SortOrder(Action<bool, string> check)
        {
            check(EmblemRules.Sort(null).Count == 0, "sort: null is empty");
            check(EmblemRules.Sort(new List<(int, int, int)>()).Count == 0, "sort: empty list");
            check(Ints(EmblemRules.Sort(new[] { (0, 1, 0) })) == "0", "sort: one item");
            // two layers: layer 1 above layer 0; on a layer, a bigger ZOrder is further back (ZOrder 1 is the front)
            var r = EmblemRules.Sort(new[] { (1, 1, 0), (0, 1, 1), (0, 3, 2), (1, 2, 3) });
            check(Ints(r) == "2,1,3,0", "sort: two layers, back to front: " + Ints(r));
            // ties keep the selection order (Pick), whatever the list order
            r = EmblemRules.Sort(new[] { (0, 2, 5), (0, 2, 1), (0, 2, 3) });
            check(Ints(r) == "1,2,0", "sort: ties by selection order: " + Ints(r));
        }

        private static void Touching(Action<bool, string> check)
        {
            check(EmblemRules.Clusters(0, null).Count == 0, "clusters: none");
            check(Ints(EmblemRules.Clusters(1, null)) == "0", "clusters: one alone");
            // 0-1 touch, 2 alone: compound 0 and 1, leave 2 out (owner Q4)
            var c = EmblemRules.Clusters(3, new[] { (0, 1) });
            check(Ints(c) == "0,1", "clusters: one alone left out: " + Ints(c));
            // two pairs of the same size: the pair with the top emblem wins
            c = EmblemRules.Clusters(4, new[] { (0, 1), (2, 3) });
            check(Ints(c) == "2,3", "clusters: two pairs: " + Ints(c));
            check(EmblemRules.AllClusters(4, new[] { (0, 1), (2, 3) }).Count == 2, "clusters: two pairs are two groups");
            // all touching through each other (a chain), links named twice or backwards
            c = EmblemRules.Clusters(4, new[] { (0, 1), (2, 1), (3, 2), (1, 0) });
            check(Ints(c) == "0,1,2,3", "clusters: all touching: " + Ints(c));
            // bad links are ignored
            c = EmblemRules.Clusters(2, new[] { (0, 0), (-1, 1), (1, 5) });
            check(Ints(c) == "1", "clusters: bad links ignored: " + Ints(c));
            // nobody touches: the biggest is one emblem, so Compound refuses ("Select two or more emblems that touch.")
            check(EmblemRules.Clusters(3, new List<(int, int)>()).Count == 1, "clusters: none touch");
            // boxes
            check(EmblemRules.BoxesMeet((0, 0, 1, 1), (1, 0, 2, 1)), "boxes touching at an edge meet");
            check(!EmblemRules.BoxesMeet((0, 0, 1, 1), (1.01, 0, 2, 1)), "boxes apart do not meet");
            check(EmblemRules.BoxesMeet((0, 0, 4, 4), (1, 1, 2, 2)), "a box inside another meets it");
            var w = EmblemRules.LeftOutWords(new[] { "Cross" });
            check(w == "\"Cross\" does not touch the others, so it was left out.", "left-out words, one: " + w);
            w = EmblemRules.LeftOutWords(new[] { "Cross", "", "Rose" });
            check(w == "\"Cross\", one emblem and \"Rose\" do not touch the others, so they were left out.", "left-out words, three: " + w);
            w = EmblemRules.LeftOutWords(new[] { "" });
            check(w == "One emblem does not touch the others, so it was left out.", "left-out words, no name: " + w);
            check(EmblemRules.LeftOutWords(new string[0]) == null, "left-out words: none");
        }

        private static void OrderTag(Action<bool, string> check)
        {
            var list = new List<EmblemRules.OrderEntry>
            {
                new EmblemRules.OrderEntry("Layer 1", true),
                new EmblemRules.OrderEntry("Art|work; \\back\\", false),
                new EmblemRules.OrderEntry("", true),
                new EmblemRules.OrderEntry(";|\\", false),
            };
            var text = EmblemRules.WriteOrder(list);
            var back = EmblemRules.ReadOrder(text, 4, out var problem);
            check(back != null && problem == null, "order tag round trip read: " + problem);
            if (back != null)
                for (int i = 0; i < list.Count; i++)
                    check(back[i].Layer == list[i].Layer && back[i].Anchor == list[i].Anchor, "order tag entry " + i + ": " + back[i].Layer);
            check(EmblemRules.WriteOrder(new[] { new EmblemRules.OrderEntry("A", false) }) == "A|0", "order tag plain: one entry");
            // refused, each with a plain message, never a throw
            check(EmblemRules.ReadOrder(text, 3, out problem) == null && problem != null && problem.Contains("4 emblems") && problem.Contains("3 hidden originals"), "wrong count refused: " + problem);
            check(EmblemRules.ReadOrder("A|1;B", 2, out problem) == null && problem != null, "missing field refused");
            check(EmblemRules.ReadOrder("A|1;B|2", 2, out problem) == null && problem != null, "bad anchor value refused");
            check(EmblemRules.ReadOrder("A|1|0", 1, out problem) == null && problem != null, "extra field refused");
            check(EmblemRules.ReadOrder("A\\", 1, out problem) == null && problem != null, "dangling backslash refused");
            check(EmblemRules.ReadOrder(null, 1, out problem) == null && problem != null, "no tag refused");
            check(EmblemRules.VersionProblem("1") == null, "version 1 is read");
            check(EmblemRules.VersionProblem("2") != null && EmblemRules.VersionProblem("2").Contains("newer DeepCarve"), "version 2 refused");
            check(EmblemRules.VersionProblem(null) != null, "no version: a problem sentence");
        }

        private static void Anchors(Action<bool, string> check)
        {
            var t = EmblemRules.AddAnchor(null, "abc", 0);
            check(t == "abc:0", "one anchor token is exactly <set id>:<n>: " + t);
            t = EmblemRules.AddAnchor(t, "abc", 2);
            t = EmblemRules.AddAnchor(t, "abc", 2);
            t = EmblemRules.AddAnchor(t, "def", 0);
            check(t == "abc:0 abc:2 def:0", "anchor tokens added once each: " + t);
            check(EmblemRules.HasAnchor(t, "abc", 2) && EmblemRules.HasAnchor(t, "def", 0), "anchors found");
            check(!EmblemRules.HasAnchor(t, "abc", 1) && !EmblemRules.HasAnchor(t, "ab", 0) && !EmblemRules.HasAnchor(t, null, 0), "other anchors not found");
            t = EmblemRules.RemoveAnchor(t, "abc", 0);
            check(t == "abc:2 def:0", "anchor removed: " + t);
            t = EmblemRules.RemoveAnchor(EmblemRules.RemoveAnchor(t, "abc", 2), "def", 0);
            check(t == null, "last anchor removed leaves no tag");
            // a damaged record: every token of the piece goes, other pieces' stay (review fix, 2026-12-09)
            t = EmblemRules.RemoveSet("abc:0 abcd:1 abc:2 def:0", "abc");
            check(t == "abcd:1 def:0", "all of one piece's anchors removed: " + t);
            check(EmblemRules.RemoveSet("abc:0 abc:3", "abc") == null, "only that piece's anchors: no tag left");
            check(EmblemRules.RemoveSet("def:0", null) == "def:0" && EmblemRules.RemoveSet(null, "abc") == null, "no piece id or no tag: unchanged");
            // the originals that were hidden before Compound (review fix, 2026-12-09)
            check(EmblemRules.WriteHidden(new int[0]) == null && EmblemRules.WriteHidden(null) == null, "none hidden: no tag");
            var hid = EmblemRules.WriteHidden(new[] { 3, 0, 3, -1 });
            check(hid == "0 3", "hidden positions sorted, once each: " + hid);
            var back = EmblemRules.ReadHidden(hid);
            check(back.Count == 2 && back.Contains(0) && back.Contains(3), "hidden positions read back");
            check(EmblemRules.ReadHidden("x 2 -4 1.5").SetEquals(new[] { 2 }) && EmblemRules.ReadHidden(null).Count == 0, "bad hidden tag: unreadable parts skipped");
        }

        private static void WindowBlock(Action<bool, string> check)
        {
            check(EmblemRules.Window(0, 0) == null, "window: nothing emblem-like, no block");
            var w = EmblemRules.Window(1, 0);
            check(w != null && !w.canCompound && !w.canUncompound && w.why == "Select two or more emblems or panels to compound them.", "window: one emblem");
            w = EmblemRules.Window(2, 0);
            check(w != null && w.canCompound && !w.canUncompound && w.why == null, "window: two emblems (or an emblem and a panel) compound");
            w = EmblemRules.Window(0, 1);
            check(w != null && !w.canCompound && w.canUncompound && w.why == null && !w.paint, "window: a compounded piece uncompounds (no paint: no paint choice)");
            check(EmblemRules.Window(0, 2, 1).paint && !EmblemRules.Window(2, 0, 1).paint, "window: the paint choice only for a painted piece");
            w = EmblemRules.Window(2, 1);
            check(w != null && !w.canCompound && w.canUncompound && w.why.StartsWith("Uncompound the compounded piece first", StringComparison.Ordinal), "window: a piece and emblems");
            // the window's count is the members rule: a built panel's pieces count once (owner Q2)
            var g = Emblems.Group(new[] { new Emblems.Row(0, null, "p1"), new Emblems.Row(1, null, "p1"), new Emblems.Row(2, "1", null) });
            check(EmblemRules.Window(g.Count, 0).canCompound, "window: a panel (two pieces) and an emblem compound");
            g = Emblems.Group(new[] { new Emblems.Row(0, null, "p1"), new Emblems.Row(1, null, "p1") });
            check(!EmblemRules.Window(g.Count, 0).canCompound, "window: one panel's pieces alone are one emblem");
        }

        // ------------------------------------------------------------------ round 3 (2026-12-09): cutting, plan 11.4

        private static List<(double X, double Y)> P(params double[] xy)
        {
            var list = new List<(double X, double Y)>();
            for (int i = 0; i + 1 < xy.Length; i += 2) list.Add((xy[i], xy[i + 1]));
            return list;
        }

        private static bool Near(double a, double b, double tol = 0.001) => Math.Abs(a - b) <= tol;

        private static void Clipping(Action<bool, string> check)
        {
            // a 2 in square (as a closed line from 0,0) cut by a 32-gon circle of radius 1 centred on its corner 2,2, turned
            // half a step so the square's sides cross the middle of a polygon side: each side loses d = cos(pi/32) inches
            var circle = new List<(double X, double Y)>();
            for (int k = 0; k < 32; k++)
            {
                double a = (k + 0.5) * 2 * Math.PI / 32;
                circle.Add((2 + Math.Cos(a), 2 + Math.Sin(a)));
            }
            double d = Math.Cos(Math.PI / 32);
            var square = P(0, 0, 2, 0, 2, 2, 0, 2, 0, 0);
            var kept = EmblemRules.ClipPolyline(square, circle);
            check(kept.Count == 2, "square cut by a circle: 2 pieces kept, got " + kept.Count);
            if (kept.Count == 2)
            {
                check(Near(EmblemRules.Length(kept[0]), 4 - d) && Near(EmblemRules.Length(kept[1]), 4 - d),
                      "square cut by a circle: each piece " + (4 - d).ToString("0.0000") + " in, got " +
                      EmblemRules.Length(kept[0]).ToString("0.0000") + " and " + EmblemRules.Length(kept[1]).ToString("0.0000"));
                check(Near(kept[0][kept[0].Count - 1].X, 2) && Near(kept[0][kept[0].Count - 1].Y, 2 - d), "square cut by a circle: first cut on the right side");
                check(Near(kept[1][0].X, 2 - d) && Near(kept[1][0].Y, 2), "square cut by a circle: second piece starts on the top side");
            }
            check(Near(kept.Sum(EmblemRules.Length), 8 - 2 * d), "square cut by a circle: total kept length");

            // a line that crosses the cover three times: out, in, out, in. Kept: 1 in, then 1 + 5/9 of the slanted side
            var cover = P(0, 0, 1, 0, 1, 1, 0, 1);
            var zig = P(-1, 0.5, 0.5, 0.5, 0.5, 2, 0.8, 0.2);
            kept = EmblemRules.ClipPolyline(zig, cover);
            double slant = Math.Sqrt(0.3 * 0.3 + 1.8 * 1.8);
            check(kept.Count == 2, "line crossing three times: 2 pieces kept, got " + kept.Count);
            if (kept.Count == 2)
            {
                check(Near(EmblemRules.Length(kept[0]), 1), "line crossing three times: first piece 1 in, got " + EmblemRules.Length(kept[0]).ToString("0.0000"));
                check(Near(EmblemRules.Length(kept[1]), 1 + slant * 5 / 9), "line crossing three times: second piece, got " + EmblemRules.Length(kept[1]).ToString("0.0000"));
                check(Near(kept[1][kept[1].Count - 1].X, 0.5 + 0.3 * 5 / 9) && Near(kept[1][kept[1].Count - 1].Y, 1), "line crossing three times: cut on the cover's top edge");
            }

            // a line wholly outside is kept whole; wholly inside is dropped; nothing and one point give nothing
            kept = EmblemRules.ClipPolyline(P(2, 2, 3, 3), cover);
            check(kept.Count == 1 && kept[0].Count == 2, "line outside the cover kept whole");
            check(EmblemRules.ClipPolyline(P(0.2, 0.2, 0.8, 0.8), cover).Count == 0, "line inside the cover dropped");
            check(EmblemRules.ClipPolyline(null, cover).Count == 0 && EmblemRules.ClipPolyline(P(1, 1), cover).Count == 0, "no line: nothing");
            check(EmblemRules.ClipPolyline(P(2, 2, 3, 3), null).Count == 1, "no cover: the line is kept");

            // a sliver shorter than 0.01 in left between the cover and the line's end is dropped
            kept = EmblemRules.ClipPolyline(P(0.5, 0.5, 1.005, 0.5), cover);
            check(kept.Count == 0, "a 0.005 in leftover is dropped");
            kept = EmblemRules.ClipPolyline(P(0.5, 0.5, 1.02, 0.5), cover);
            check(kept.Count == 1 && Near(EmblemRules.Length(kept[0]), 0.02), "a 0.02 in leftover is kept");
        }

        private static void EdgeSorting(Action<bool, string> check)
        {
            // bottom A (0,0)-(4,4), middle B (3,1)-(6,3), top C (5,0)-(7,2)
            IList<(double X, double Y)> A = P(0, 0, 4, 0, 4, 4, 0, 4), B = P(3, 1, 6, 1, 6, 3, 3, 3), C = P(5, 0, 7, 0, 7, 2, 5, 2);
            IList<IList<(double X, double Y)>> L(params IList<(double X, double Y)>[] p) => p.ToList();
            var none = L();
            var D = EmblemRules.Edge.Drop; var S = EmblemRules.Edge.Seam; var O = EmblemRules.Edge.Outer;

            // the top one (nothing above it): its edge across B is a seam, its bottom edge is outer
            check(EmblemRules.SortEdge(P(5, 1, 5, 2), none, L(A, B)) == S, "top: edge across a lower emblem is a seam");
            check(EmblemRules.SortEdge(P(5, 0, 7, 0), none, L(A, B)) == O, "top: edge outside every other is outer");
            // the middle one: across A a seam, under C dropped, outside both outer
            check(EmblemRules.SortEdge(P(3, 1, 3, 3), L(C), L(A)) == S, "middle: edge across the bottom one is a seam");
            check(EmblemRules.SortEdge(P(5.2, 1, 6, 1), L(C), L(A)) == D, "middle: edge under the top one is dropped");
            check(EmblemRules.SortEdge(P(4, 3, 6, 3), L(C), L(A)) == O, "middle: edge outside the others is outer");
            // the bottom one: under B dropped, its far side outer
            check(EmblemRules.SortEdge(P(4, 1, 4, 3), L(B, C), none) == D, "bottom: edge under a higher one is dropped");
            check(EmblemRules.SortEdge(P(0, 0, 0, 4), L(B, C), none) == O, "bottom: edge outside the others is outer");
            // under a higher one wins over across a lower one
            check(EmblemRules.SortEdge(true, true) == D && EmblemRules.SortEdge(false, true) == S && EmblemRules.SortEdge(false, false) == O, "edge rule order");

            // crossings told apart by their point (review fix, 2026-12-09): the same place twice is one split, two places
            // with the same offset inside their own segments are two
            var used = new List<(double X, double Y)> { (1, 0.5) };
            check(EmblemRules.SamePoint(used, 1 + 5e-6, 0.5 - 5e-6), "a crossing met twice is split once");
            check(!EmblemRules.SamePoint(used, 1, 2.5) && !EmblemRules.SamePoint(used, 1.001, 0.5), "two crossings apart are both split");
            check(!EmblemRules.SamePoint(null, 1, 0.5) && !EmblemRules.SamePoint(new List<(double X, double Y)>(), 1, 0.5), "no crossing yet: split");

            // the warnings: repeats said once, empty is null
            check(EmblemRules.Warnings(null) == null && EmblemRules.Warnings(new[] { "", " " }) == null, "no warnings: nothing said");
            check(EmblemRules.Warnings(new[] { "A.", "B.", "A." }) == "A.\nB.", "warnings said once each");
        }

        private static void Polish(Action<bool, string> check)
        {
            // the size question (plan 3 step 19): above 5,000 lines or 200,000 points
            check(!EmblemRules.TooBig(5000, 200000), "5,000 lines and 200,000 points: no question");
            check(EmblemRules.TooBig(5001, 10) && EmblemRules.TooBig(10, 200001), "above either limit: asked");
            var big = EmblemRules.BigWords(6200, 250000);
            check(big.Contains("6,200 lines") && big.Contains("250,000 points") && big.EndsWith("Go ahead?"), "size question words: " + big);

            // RPC_E_SERVERFAULT is tried once more with Optimization off (plan 3 step 21)
            check(EmblemRules.IsServerFault(unchecked((int)0x80010105)) && !EmblemRules.IsServerFault(unchecked((int)0x80004005)) && !EmblemRules.IsServerFault(0), "server fault code");

            // effects on the piece, by CorelDRAW's type name
            check(EmblemRules.EffectWord("cdrEnvelope") == "an envelope" && EmblemRules.EffectWord("cdrPerspective") == "a perspective", "envelope and perspective words");
            check(EmblemRules.EffectWord("cdrDropShadow") == "a drop shadow" && EmblemRules.EffectWord("PowerClip") == "a PowerClip", "shadow and PowerClip words");
            check(EmblemRules.EffectWord(null) == null && EmblemRules.EffectWord("cdrNone") == null && EmblemRules.EffectWord("cdrSomethingNew") == "an effect", "no effect and an unknown effect");

            // edits inside the piece: node counts against DeepCarveEmblemParts
            check(!EmblemRules.PartsEdited("12;40;8", new[] { 12, 40, 8 }), "same node counts: not edited");
            check(EmblemRules.PartsEdited("12;40;8", new[] { 12, 41, 8 }), "a node added: edited");
            check(EmblemRules.PartsEdited("12;40;8", new[] { 12, 40 }) && EmblemRules.PartsEdited("12;40", new[] { 12, 40, 3 }), "a part deleted or added: edited");
            check(!EmblemRules.PartsEdited(null, new[] { 1 }) && !EmblemRules.PartsEdited("", new int[0]) && !EmblemRules.PartsEdited("12;x;8", new[] { 1, 2, 3 }), "no or unreadable tag: can't tell, not asked");

            // line colour against the piece's one paint (round 5 writes it)
            check(!EmblemRules.ColourEdited(null, new[] { "#ff0000" }), "no paint: nothing to compare");
            check(!EmblemRules.ColourEdited("#C9A227", new[] { "#c9a227", "c9a227", null }), "the paint's colour (any case, unreadable skipped)");
            check(EmblemRules.ColourEdited("#c9a227", new[] { "#c9a227", "#000000" }), "a colour put on by hand: edited");

            // ONE question for all of it (plan 4 step 3), null when there is nothing to ask
            check(EmblemRules.UncompoundQuestion(null) == null && EmblemRules.UncompoundQuestion(new[] { new EmblemRules.PieceCheck() }) == null, "nothing to ask: no question");
            var q = EmblemRules.UncompoundQuestion(new[] { new EmblemRules.PieceCheck { Effects = { "an envelope" }, Edited = true } });
            check(q != null && q.StartsWith("This piece has an effect on it (an envelope).") && q.Contains("This piece was edited after it was compounded.") && q.EndsWith("Go ahead?"),
                  "one piece, effect and edits: " + q);
            q = EmblemRules.UncompoundQuestion(new[]
            {
                new EmblemRules.PieceCheck { Name = "Rose and cross", Effects = { "an envelope", "a contour", "an envelope" } },
                new EmblemRules.PieceCheck { Damaged = true }
            });
            check(q != null && q.Contains("The piece \"Rose and cross\" has an effect on it (an envelope).") && q.Contains("The piece \"Rose and cross\" has a contour on it.") &&
                  q.Contains("came from in one of the pieces."), "two pieces, named and not: " + q);
            // a shadow sits on top of the piece and is lost; it does not reshape the emblems (review 2026-12-09)
            check(EmblemRules.EffectLost("a drop shadow") && EmblemRules.EffectLost("a lens") && !EmblemRules.EffectLost("an envelope") && !EmblemRules.EffectLost("an effect"), "lost and reshaping effects");
            q = EmblemRules.UncompoundQuestion(new[] { new EmblemRules.PieceCheck { Effects = { "a drop shadow", "an inner shadow" } } });
            check(q != null && q.StartsWith("This piece has a drop shadow and an inner shadow on it. The emblems come back without them: they will be lost.") && !q.Contains("changed by"),
                  "shadows: lost words: " + q);
        }

        // round 5 (2026-12-09): the shop paint list, Black and White, the line paint tag and the plot key
        private static void Paint(Action<bool, string> check)
        {
            var shop = EmblemColours.ShopPaints(null);
            check(string.Join("|", shop.Select(p => p.Name)) == "Black|White|Gold|Silver|Bronze|Gold leaf", "default shop paints: " + string.Join("|", shop.Select(p => p.Name)));
            var unknown = new List<string>();
            shop = EmblemColours.ShopPaints(" gold | Nonsense |Blue||Gold", unknown);
            check(shop.Count == 2 && shop[0].Name == "Gold" && shop[1].Name == "Blue" && unknown.SequenceEqual(new[] { "Nonsense" }), "shop paints: unknown skipped, twice once");
            check(EmblemColours.ShopPaints("   ").Count == 6, "blank shop setting -> default");

            // owner Q9-1: Black and White at the end of the list, kind Plain; nothing else moved
            var all = FillsPaints.BuiltIn;
            check(all.Length >= 2 && all[all.Length - 2].Name == "Black" && all[all.Length - 1].Name == "White", "Black and White are last");
            check(all.Count(p => p.IsPlain) == 2 && FillsPaints.Find("black").Hex == "#000000" && FillsPaints.Find("White").Hex == "#FFFFFF", "Black and White: Plain, exact hex");
            check(all[0].Name == "Violet" && all.Count(p => p.Kind == "Lithichrome") == 21 && FillsPaints.Find("Copper leaf") == all[all.Length - 3], "the other paints kept their places");
            check(FillsPaints.Find("Black").Label == "Black (paint)", "Black's label: " + FillsPaints.Find("Black").Label);
            // ExactColor skips Plain: checked on the list it searches (no CorelDRAW color here)
            check(!all.Where(p => !p.IsPlain).Any(p => p.Hex == "#000000" || p.Hex == "#FFFFFF"), "no other paint is plain black or white, so ExactColor never reads K100/K0 as paint");

            // the design library's list from deepcarve.design (DesignLibrarySync): its order, Black and White last, leaf as gradients
            var lib = DesignLibrarySync.Paints(Newtonsoft.Json.Linq.JObject.Parse(@"{ ""format"": ""deepcarve-library-1"", ""granites"": [],
              ""paints"": [ { ""name"": ""White"", ""kind"": ""Plain"", ""hex"": ""#ffffff"" }, { ""name"": ""Shop Teal"", ""kind"": ""Lithichrome"", ""hex"": ""#118888"" },
                            { ""name"": ""Bad"", ""hex"": ""red"" }, { ""name"": ""Black"", ""kind"": ""Plain"", ""hex"": ""#000000"" }, { ""name"": ""Bronze"", ""kind"": ""Metallic"", ""hex"": ""#5d4732"" } ],
              ""leaf"": [ { ""name"": ""Rose gold leaf"", ""hex"": ""#d4a0a0"", ""stops"": [[0, ""#b76e79""], [100, ""#f2c1c8""]] }, { ""name"": ""Silver leaf"", ""stops"": [[0, ""#8b9096""], [52, ""#f8f9fa""], [100, ""#91969c""]] } ] }"));
            check(lib != null && string.Join("|", lib.Select(p => p.Name)) == "Shop Teal|Bronze|Rose gold leaf|Silver leaf|White|Black", "library paints: " + (lib == null ? "none" : string.Join("|", lib.Select(p => p.Name))));
            check(lib != null && lib[0].Hex == "#118888" && lib[1].Kind == "Metallic" && lib[2].IsLeaf && lib[2].Type == EngravingTypes.GoldLeaf && lib[3].Type == EngravingTypes.SilverLeaf
                && lib[2].Stops[1] == "#F2C1C8@100" && lib[3].Hex == "#F8F9FA" && lib[4].IsPlain, "library paints: kinds, leaf types and stops");
            check(DesignLibrarySync.Paints(null) == null && DesignLibrarySync.Paints(Newtonsoft.Json.Linq.JObject.Parse(@"{ ""paints"": [], ""leaf"": [] }")) == null, "no library list -> the built-in one");
            check(DesignLibrarySync.AsJpeg(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }).Length == 4 && DesignLibrarySync.AsJpeg(new byte[] { 1, 2, 3 }) == null, "library pictures: JPEG kept, junk refused");

            // the line paint tag
            var lp = new LinePaint { Paint = "Gold leaf", Type = EngravingTypes.GoldLeaf, Was = "#00ff00" };
            var back = EmblemColours.ParseLinePaint(EmblemColours.WriteLinePaint(lp));
            check(back != null && back.Paint == "Gold leaf" && back.Type == EngravingTypes.GoldLeaf && back.Was == "#00FF00", "line paint tag round trip");
            check(EmblemColours.ParseLinePaint(null) == null && EmblemColours.ParseLinePaint("not json") == null && EmblemColours.ParseLinePaint("{\"type\":\"x\"}") == null, "bad line paint tags");
            back = EmblemColours.ParseLinePaint("{\"paint\":\"Blue\",\"was\":\"red\"}");
            check(back != null && back.Type == EngravingTypes.LithichromePaint && back.Was == null, "no type -> paint; a bad was is dropped");
            check(EmblemColours.WriteLinePaint(null) == null && EmblemColours.WriteLinePaint(new LinePaint { Paint = " " }) == null, "nothing to write");

            // the plot weld key (plan 9.7)
            check(EmblemRules.PlotKey("{\"paint\":\"Gold\",\"was\":\"#000000\"}", null, "c#82743D") == "c#000000", "line paint keys by the colour before");
            check(EmblemRules.PlotKey(null, "{\"granite\":\"gt/JetBlack\",\"finish\":\"Frost\",\"k\":10}", "tBitmap") == "k10", "granite frost panel keys as its finish");
            check(EmblemRules.PlotKey(null, null, "kToday") == "kToday" && EmblemRules.PlotKey("{\"paint\":\"Gold\"}", "{bad", "x") == "x", "nothing usable -> today's key");
        }

        // round 5 (2026-12-09): the 50% rule (owner Q10-5) and the paint packet (owner Q10-4)
        private static void StoneAndPacket(Action<bool, string> check)
        {
            check(EmblemStone.Pick(10, new[] { ("die", 7.0, 500.0), ("base", 3.0, 300.0) }) == "die", "70/30 -> the first");
            check(EmblemStone.Pick(10, new[] { ("die", 5.0, 500.0), ("base", 5.0, 300.0) }) == "base", "50/50 -> the smaller stone");
            check(EmblemStone.Pick(10, new[] { ("a", 4.0, 100.0), ("b", 3.5, 50.0), ("c", 2.5, 20.0) }) == "a", "40/35/25 -> the largest overlap");
            check(EmblemStone.Pick(10, new[] { ("a", 0.0, 100.0) }) == null && EmblemStone.Pick(10, new (string, double, double)[0]) == null && EmblemStone.Pick(0, new[] { ("a", 1.0, 1.0) }) == null, "no overlap -> null");

            var totals = new Dictionary<string, ShapeBuilder.PaintUse>();
            PaintPacket.Add(totals, "Gold", 2.04);
            PaintPacket.Add(totals, "gold", 1.0);
            PaintPacket.Add(totals, "Black", PaintPacket.LineArea(10, 0.02));
            PaintPacket.Add(totals, "White", 0.01);
            PaintPacket.Add(totals, "Blue", double.NaN);
            PaintPacket.Add(totals, " ", 5);
            var list = PaintPacket.Totals(totals);
            check(list.Count == 2 && list[0].Paint == "Black" && Math.Abs(list[0].SquareInches - 0.2) < 1e-9 && list[1].Paint == "Gold" && Math.Abs(list[1].SquareInches - 3.0) < 1e-9,
                  "packet totals: " + string.Join(", ", list.Select(u => u.Paint + " " + u.SquareInches)));
            check(PaintPacket.LineArea(10, 0.05) == 0.5 && PaintPacket.LineArea(-1, 1) == 0 && PaintPacket.LineArea(1, double.NaN) == 0, "line area");
            check(PaintPacket.Totals(null).Count == 0, "no totals");

            var J = (Func<string, Newtonsoft.Json.Linq.JObject>)Newtonsoft.Json.Linq.JObject.Parse;
            check(PaintPacket.PieceKeyOf(J("{\"stone\":\"s1\",\"part\":\"Die\"}")) == "s1|main", "single stone -> main");
            check(PaintPacket.PieceKeyOf(J("{\"stone\":\"s1\",\"part\":\"Die\",\"partId\":\"p2\",\"pieceId\":\"p2\"}")) == "s1|p2", "assembly piece");
            check(PaintPacket.PieceKeyOf(J("{\"stone\":\"s1\",\"partId\":\"p2-wingL\"}")) == "s1|p2", "a wing belongs to its piece");
            check(PaintPacket.PieceKeyOf(J("{\"stone\":\"s1\",\"partId\":\"p2\",\"view\":\"end\"}")) == null && PaintPacket.PieceKeyOf(J("{\"stone\":\"s1\",\"preview\":true}")) == null &&
                  PaintPacket.PieceKeyOf(J("{\"part\":\"Die\"}")) == null && PaintPacket.PieceKeyOf(null) == null, "no key for end views, previews, no stone");
            check(PaintPacket.Matches("s1|main", "s1|p1", true) && !PaintPacket.Matches("s1|main", "s1|p1", false) && PaintPacket.Matches("s1|p2-wingL", "s1|p2", false) &&
                  !PaintPacket.Matches("s2|p2", "s1|p2", false) && PaintPacket.Matches(ShapeBuilder.PaintCount.Key("s1", "p2"), "s1|p2", false), "quote keys match pieces");
        }

        // round 6, 2026-12-09 (emblem plan 9.5 / 11.7; owner Q10-2 sunk panel, Q10-3 square corners)
        private static void PanelRebuild(Action<bool, string> check)
        {
            // the build tag round trip
            var o = new PanelsOptions { Type = "double", Hard = 0.07, Frost = 0.2, Bar = 0.3, Scallop = true, Radius = 1.25, Inside = true, Filled = false, Recreate = false, Offset = -0.5 };
            var back = PanelsOptions.FromJson(o.ToJson(), new PanelsOptions());
            check(back != null && back.Type == "double" && back.Hard == 0.07 && back.Frost == 0.2 && back.Bar == 0.3 && back.Scallop && back.Radius == 1.25
                  && back.Inside && !back.Filled && !back.Recreate && back.Offset == -0.5, "build tag round trip: " + o.ToJson());
            var sunk = PanelsOptions.FromJson(new PanelsOptions { Type = "sunk" }.ToJson(), new PanelsOptions());
            check(sunk != null && sunk.Type == "sunk", "sunk survives the build tag");
            var dflt = new PanelsOptions { Type = "single", Hard = 0.11 };
            var damaged = PanelsOptions.FromJson("{\"Type\":\"fancy\",\"Hard\":-1,\"Bar\":\"wide\",\"Scallop\":\"yes\"}", dflt);
            check(damaged != null && damaged.Type == "single" && damaged.Hard == 0.11 && damaged.Bar == dflt.Bar && !damaged.Scallop, "a damaged build tag keeps the defaults");
            check(PanelsOptions.FromJson("not json", dflt) == null && PanelsOptions.FromJson(null, dflt) == null && PanelsOptions.FromJson("[1]", dflt) == null, "no build tag");

            // sunk is a known style, with words for the window
            check(PanelsOptions.IsType("sunk") && !PanelsOptions.IsType("fancy") && !PanelsOptions.IsType(null), "sunk is a known type");
            check(WindowContract.PanelStyleType("Sunk panel") == "sunk" && WindowContract.PanelStyleLabel("sunk") == "Sunk panel", "sunk panel words");
            var chk = new PanelsOptions { Type = "sunk" };
            chk.Check();
            check(chk.Type == "sunk" && chk.Rings().Count == 0 && chk.Thickness() == 0, "a sunk panel has no lines");

            // older panels read from their pieces (no build tag)
            PanelRingSpec R(double f, double t, int k) => new PanelRingSpec { From = f, To = t, K = k };
            var d = new PanelsOptions { Type = "single", Hard = 0.09, Frost = 0.125, Bar = 0.25, Radius = 0.75 };
            var none = PanelsOptions.ReadOld(new List<PanelRingSpec>(), null, null, d);
            check(none.Type == "frost", "no ring -> steeled panel only");
            check(PanelsOptions.ReadOld(new List<PanelRingSpec>(), null, null, d, EngravingTypes.SunkPanel).Type == "sunk", "no ring, Sunk panel -> sunk");
            var single = PanelsOptions.ReadOld(new[] { R(0, 0.06, 100) }, null, null, d);
            check(single.Type == "single" && Math.Abs(single.Hard - 0.06) < 1e-9, "single");
            var sf = PanelsOptions.ReadOld(new[] { R(0.06, 0.26, 10), R(0, 0.06, 100) }, null, null, d);
            check(sf.Type == "single-frost" && Math.Abs(sf.Hard - 0.06) < 1e-9 && Math.Abs(sf.Frost - 0.2) < 1e-9, "single-frost (rings in any order)");
            var dbl = PanelsOptions.ReadOld(new[] { R(0, 0.08, 100), R(0.08, 0.38, 10), R(0.38, 0.46, 100) }, null, null, d);
            check(dbl.Type == "double" && Math.Abs(dbl.Hard - 0.08) < 1e-9 && Math.Abs(dbl.Bar - 0.3) < 1e-9, "double");
            var sc = PanelsOptions.ReadOld(new[] { R(0, 0.09, 100) }, "scallop;1.5;0.09", null, d);
            check(sc.Scallop && sc.Radius == 1.5 && sc.Inside, "scallop with an inset");
            var ol = PanelsOptions.ReadOld(null, null, "0.07;0.37;0.44", d);
            check(!ol.Filled && ol.Type == "double" && Math.Abs(ol.Hard - 0.07) < 1e-9 && Math.Abs(ol.Bar - 0.3) < 1e-9, "cutting outline, double");
            check(PanelsOptions.ReadOld(null, null, "", d).Type == "frost" && !PanelsOptions.ReadOld(null, null, "", d).Filled, "cutting outline, no lines");
            var odd = PanelsOptions.ReadOld(new[] { R(0, 0.1, 10), R(0.1, 0.2, 10) }, "scallop;wide", "x;y", d);
            check(odd.Type == "single" && odd.Hard == 0.09 && !odd.Scallop && odd.Filled, "unreadable pieces keep the defaults");
            check(PanelsOptions.ReadOld(null, null, null, null).Type == new PanelsOptions().Type, "no defaults: the shop standard");

            // the sunk panel shadow offset: 3% of the smaller side, 0.05 to 0.15 in
            check(PanelsOptions.ShadowOffset(1, 1) == 0.05, "small panel shadow");
            check(Math.Abs(PanelsOptions.ShadowOffset(30, 4) - 0.12) < 1e-9, "shadow 3% of the smaller side");
            check(PanelsOptions.ShadowOffset(100, 100) == 0.15 && PanelsOptions.ShadowOffset(-20, 40) == 0.15, "large panel shadow");
            check(PanelsOptions.ShadowOffset(double.NaN, 1) == 0.05, "shadow limits");

            // the box a shadow was cut for (review, 2026-12-09): a stretched or moved panel gets its shadow made again
            var sb = new PanelBox(1, 10, 21, 2);
            var st = PanelsBuilder.BoxText(sb);
            check(st == "1.0000 10.0000 21.0000 2.0000", "shadow box text");
            check(PanelsBuilder.BoxMatches(st, sb), "shadow box round trip");
            check(PanelsBuilder.BoxMatches(st, new PanelBox(1.001, 10, 21, 2)), "shadow box within 0.002 in");
            check(!PanelsBuilder.BoxMatches(st, new PanelBox(1, 10, 22, 2)), "stretched panel: shadow made again");
            check(!PanelsBuilder.BoxMatches(st, new PanelBox(2, 11, 22, 3)), "moved panel: shadow made again");
            check(!PanelsBuilder.BoxMatches(null, sb) && !PanelsBuilder.BoxMatches("", sb) && !PanelsBuilder.BoxMatches("1 2 3", sb)
                && !PanelsBuilder.BoxMatches("1 x 21 2", sb) && !PanelsBuilder.BoxMatches("NaN 10 21 2", sb), "damaged shadow box");

            // the Rebuild block's values (owner Q10-3: take off rounds = square corners)
            var own = new PanelsOptions { Type = "double", Hard = 0.09, Scallop = true, Radius = 0.75, Recreate = false, Offset = 0.5 };
            var sq = PanelsRebuild.Apply(own, Newtonsoft.Json.Linq.JObject.Parse("{\"type\":\"Single line\",\"corners\":\"square\",\"hard\":\"0.1\"}"), "scallop");
            check(sq.Type == "single" && !sq.Scallop && sq.Recreate && sq.Offset == 0 && sq.Hard == 0.1, "double to single, scallop off, square on its box");
            var rounded = PanelsRebuild.Apply(own, Newtonsoft.Json.Linq.JObject.Parse("{\"corners\":\"square\"}"), "rounded");
            check(rounded.Recreate && !rounded.Scallop, "rounded rectangle squared");
            var kept = PanelsRebuild.Apply(own, Newtonsoft.Json.Linq.JObject.Parse("{\"corners\":\"drawn\"}"), "rounded");
            check(!kept.Recreate && !kept.Scallop, "rounded rectangle kept as drawn");
            var curve = PanelsRebuild.Apply(own, Newtonsoft.Json.Linq.JObject.Parse("{\"corners\":\"drawn\",\"type\":\"sunk\"}"), "curve");
            check(!curve.Recreate && curve.Type == "sunk", "a drawn curve stays as drawn");
            var rect = PanelsRebuild.Apply(own, Newtonsoft.Json.Linq.JObject.Parse("{\"corners\":\"drawn\",\"rectangle\":true,\"filled\":false}"), "curve");
            check(rect.Recreate && !rect.Filled, "Make rectangle");
            var same = PanelsRebuild.Apply(own, null, "scallop");
            check(same.Type == "double" && same.Scallop && same.Radius == 0.75, "no changes keep the panel's own values");
            bool Refused(string json) { try { PanelsRebuild.Apply(own, Newtonsoft.Json.Linq.JObject.Parse(json), "rect"); return false; } catch (ToolStop) { return true; } }
            check(Refused("{\"type\":\"Fancy\"}") && Refused("{\"hard\":0}") && Refused("{\"hard\":\"wide\"}") && Refused("{\"corners\":\"round\"}") && Refused("{\"radius\":30}"), "bad values are refused");
        }
    }
}
