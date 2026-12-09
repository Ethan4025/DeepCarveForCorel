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
    }
}
