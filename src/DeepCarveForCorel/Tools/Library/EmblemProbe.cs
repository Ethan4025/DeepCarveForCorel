using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The CorelDRAW checks of Compound emblems and Uncompound emblems (docs\Emblem-Editor-Plan.md 6.2 and 11.5; round 4,
    /// 2026-12-09), code only. It makes a NEW blank drawing, draws a panel, a rose and a cross, compounds and uncompounds
    /// them, writes PASS / FAIL lines to the DeepCarve log ("emblem probe ..."), then closes the drawing WITHOUT saving and
    /// goes back to <paramref name="back"/>. It never opens an order file, writes no settings and sends nothing anywhere.
    /// The questions Compound and Uncompound ask are answered by the probe itself (ToolDialogs.Scripted), and put back
    /// afterwards. The build check does not run it (it needs CorelDRAW); nothing on a menu starts it yet.
    /// Not covered here (live checks for the owner, plan 6.2 steps 7, 9d, 11): save and reopen, CorelDRAW's own DXF / PDF
    /// export and Align / snapping with the hidden emblems, and the size question on 5,000+ lines.
    /// </summary>
    internal static class EmblemProbe
    {
        /// <summary>Runs the checks. Returns the PASS / FAIL lines (also in the log). <paramref name="back"/>: the drawing
        /// to bring to the front again afterwards (null: none).</summary>
        internal static List<string> Run(Document back)
        {
            var app = ToolKit.App ?? throw new ToolStop("CorelDRAW is not ready.");
            var lines = new List<string>();
            void Line(bool ok, string what)
            {
                var t = (ok ? "PASS: " : "FAIL: ") + what;
                lines.Add(t);
                Log.Write("emblem probe " + t);
            }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { Line(false, what + ": " + ex.GetType().Name + " " + ex.Message); } }

            var oldScript = ToolDialogs.Scripted;
            string asked = null;
            bool answer = true;
            ToolDialogs.Scripted = (kind, title, message) => { asked = message; return kind == "confirm" ? (object)answer : null; };
            Document doc = null;
            try
            {
                doc = app.CreateDocument();
                doc.Unit = cdrUnit.cdrInch;
                var page = doc.ActivePage;
                var low = doc.ActiveLayer;

                // 1. a panel, a rose of three closed rings, and a cross in front on a higher layer (plan 6.2 step 1)
                var panel = low.CreateRectangle2(1, 1, 8, 5);
                panel.Name = "Probe panel";
                var rings = new List<Shape> { low.CreateEllipse2(5, 3.5, 1.2, 1.2), low.CreateEllipse2(5, 3.5, 0.8, 0.8), low.CreateEllipse2(5, 3.5, 0.4, 0.4) };
                foreach (var r in rings) r.ConvertToCurves();
                var rose = LinesGeometry.Range(rings).Group();
                rose.Name = "Probe rose";
                var high = page.CreateLayer("Probe top");
                var cross = high.CreateEllipse2(5, 4.6, 0.35, 0.9);
                cross.Name = "Probe cross";
                var all = new List<Shape> { panel, rose, cross };
                foreach (var s in all) { try { s.Outline.SetProperties(0.02); } catch { } }
                var nodesBefore = all.Select(EmblemCompound.Nodes).ToList();

                void Select(IEnumerable<Shape> shapes) { doc.ClearSelection(); LinesGeometry.Range(shapes).CreateSelection(); }
                Shape Picked() { try { return doc.SelectionRange.Count == 1 ? doc.SelectionRange[1] : null; } catch { return null; } }
                bool Visible(Shape s) { try { return s.Visible; } catch { return false; } }

                Try("mark", () =>
                {
                    ToolKit.Run("Mark as emblem", d => Emblems.Mark(LinesGeometry.Range(all), true));
                    Line(all.All(Emblems.IsEmblem), "the panel, rose and cross are marked");
                    Select(new[] { cross });
                    Line(WindowRead.Read().Kind == WindowKinds.Emblem, "a marked emblem shows the Emblem part of the DeepCarve window");
                });

                // 2-3. Compound (plan 6.2 steps 2-3)
                Shape set = null;
                Try("compound", () =>
                {
                    Select(all);
                    EmblemCompound.Compound(out bool cancelled);
                    set = Picked();
                    Line(!cancelled && set != null && Emblems.IsSet(set), "Compound makes one piece and selects it");
                    if (set == null) return;
                    Shape og = null;
                    var parts = new List<Shape>();
                    foreach (Shape k in set.Shapes) { if (Emblems.IsOriginal(k)) og = k; else if (Emblems.IsPart(k)) parts.Add(k); }
                    Line(og != null && !Visible(og), "the emblems are kept hidden inside the piece");
                    Line(og != null && og.Shapes.Count == 3, "all three emblems are inside");
                    var outer = parts.Where(p => ToolKit.GetTag(p, Emblems.RoleTag) == "outer").ToList();
                    Line(outer.Count == 1, "one joined outer line");
                    Line(outer.Count == 1 && FillNone(outer[0]), "the joined outer line has no fill");
                    Line(ToolKit.GetTag(set, Emblems.PartsTag) == EmblemCompound.PartsCounts(set), "the made parts' node counts are written");
                    Line(cross.Layer.Name == high.Name, "the piece sits on the top emblem's layer");
                    if (og != null)
                    {
                        var kids = new List<Shape>();
                        foreach (Shape k in og.Shapes) kids.Add(k);
                        kids.Reverse();   // bottom to top, as Compound wrote them
                        Line(kids.Select(EmblemCompound.Nodes).SequenceEqual(nodesBefore), "the hidden emblems are untouched (node counts)");
                    }
                    Select(new[] { set });
                    Line(WindowRead.Read().Kind == WindowKinds.Emblem, "a compounded piece shows the Emblem part");
                });
                if (set == null) return lines;

                // 4-5. move, turn and size the piece, then Uncompound (plan 6.2 steps 4-5)
                Try("uncompound", () =>
                {
                    set.Move(2, 0);
                    set.Rotate(10);
                    set.Stretch(1.2, 1.2);
                    asked = null;
                    EmblemCompound.Uncompound(LinesGeometry.Range(new[] { set }), false, out bool cancelled);
                    Line(!cancelled && asked == null, "a piece that was only moved, turned and sized asks nothing");
                    Line(all.All(s => LinesGeometry.Alive(s) && Visible(s)), "the three emblems are back and shown");
                    Line(LayerOf(panel) == low.Name && LayerOf(rose) == low.Name && LayerOf(cross) == high.Name, "each emblem is back on its own layer");
                    Line(all.All(s => ToolKit.GetTag(s, Emblems.Tag) == Emblems.MarkedValue), "they are still marked as emblems");
                    Line(all.Select(EmblemCompound.Nodes).SequenceEqual(nodesBefore), "they come back with the same nodes");
                });

                // 6. one Ctrl+Z each (plan 6.2 step 6)
                Try("undo", () =>
                {
                    doc.Undo(1);
                    var again = FindSet(page);
                    Line(again != null, "one Undo after Uncompound gives the piece back");
                    doc.Undo(1);   // the size
                    doc.Undo(1);   // the turn
                    doc.Undo(1);   // the move
                    doc.Undo(1);   // Compound
                    Line(FindSet(page) == null && all.All(s => LinesGeometry.Alive(s) && Visible(s)), "Undo of Compound brings back the emblems as they were");
                });

                // 9b. the Uncompound question: edits inside the piece (plan 6.2 step 9b, 11.5)
                Try("edited piece", () =>
                {
                    Select(all);
                    EmblemCompound.Compound(out _);
                    var piece = Picked();
                    if (piece == null || !Emblems.IsSet(piece)) { Line(false, "Compound again for the edit check"); return; }
                    Shape detail = null;
                    foreach (Shape k in piece.Shapes) if (Emblems.IsPart(k) && ToolKit.GetTag(k, Emblems.RoleTag) == "detail") { detail = k; break; }
                    if (detail == null) { Line(false, "a made detail part to edit"); return; }
                    ToolKit.Run("Probe edit", d => detail.Delete());
                    answer = false; asked = null;
                    EmblemCompound.Uncompound(LinesGeometry.Range(new[] { piece }), false, out bool cancelled);
                    Line(cancelled && asked != null && asked.Contains("was edited"), "an edited piece asks first");
                    Line(LinesGeometry.Alive(piece) && Emblems.IsSet(piece), "No changes nothing");
                    answer = true;
                    EmblemCompound.Uncompound(LinesGeometry.Range(new[] { piece }), false, out cancelled);
                    Line(!cancelled && all.All(s => LinesGeometry.Alive(s) && Visible(s)), "Yes brings the emblems back");
                });

                // 9. refusals: nothing changes (plan 6.2 step 9)
                Try("refusals", () =>
                {
                    int count = page.Shapes.Count;
                    var loose = low.CreateEllipse2(15, 15, 0.5, 0.5);
                    Select(new[] { panel, loose });
                    Line(Stops(() => EmblemCompound.Compound(out _)), "an emblem with a shape not marked is refused");
                    ToolKit.SetTag(loose, Emblems.Tag, Emblems.MarkedValue);
                    Select(new[] { panel, loose });
                    Line(Stops(() => EmblemCompound.Compound(out _)), "two emblems that don't touch are refused");
                    loose.Delete();
                    // a locked emblem: CorelDRAW may not let a locked shape be selected, so only checked when it is
                    cross.Locked = true;
                    Select(all);
                    if (doc.SelectionRange.Count == 3) Line(Stops(() => EmblemCompound.Compound(out _)), "a locked emblem is refused");
                    doc.ClearSelection();
                    cross.Locked = false;
                    Line(page.Shapes.Count == count && FindSet(page) == null, "a refusal changes nothing");
                });
            }
            catch (Exception ex) { Line(false, "probe stopped: " + ex.GetType().Name + " " + ex.Message); }
            finally
            {
                ToolDialogs.Scripted = oldScript;
                try { if (doc != null) { doc.Dirty = false; ((IVGDocument)doc).Close(); } } catch (Exception ex) { Log.Write("emblem probe: scratch drawing not closed: " + ex.Message); }
                try { back?.Activate(); } catch { }
            }
            Log.Write("emblem probe: " + lines.Count(l => l.StartsWith("PASS")) + " passed, " + lines.Count(l => l.StartsWith("FAIL")) + " failed");
            return lines;
        }

        private static bool Stops(Action a)
        {
            try { a(); return false; } catch (ToolStop) { return true; }
        }

        private static bool FillNone(Shape s)
        {
            foreach (var leaf in ToolKit.Leaves(s)) { try { if (leaf.Fill.Type != cdrFillType.cdrNoFill) return false; } catch { } }
            return true;
        }

        private static string LayerOf(Shape s)
        {
            try { return s.Layer.Name; } catch { return null; }
        }

        private static Shape FindSet(Page page)
        {
            try
            {
                foreach (Layer l in page.Layers)
                    foreach (Shape s in l.Shapes)
                        if (Emblems.IsSet(s)) return s;
            }
            catch { }
            return null;
        }
    }
}
