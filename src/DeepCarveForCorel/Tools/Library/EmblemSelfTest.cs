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
    }
}
