using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The bas-relief (low relief carving) look for emblems and panels on a proof: two soft shadow copies down and to the
    /// right, two highlight copies up and to the left (light from the top left), behind the carving, all grouped with it.
    /// Plain vector shapes with flat transparency, so it prints and exports to PDF as seen. The group is tagged
    /// "DeepCarveRelief" = "1" and "DeepCarveLook" = "Bas-relief" (listed as an engraving type; kept apart from
    /// DeepCarveEngrave so the carving's own cut type inside the group is still listed). The shadow and highlight copies
    /// are plain curves (live text in them is converted, pictures and an outline letter's hidden words are left out),
    /// carry no other DeepCarve tag, and every shape in them is tagged "DeepCarveReliefPart" = "shadow" / "light" and
    /// DeepCarvePlot = "omit" (never on a plot page, in a cut file or in a letter count).
    /// Running the tool on a bas-relief group takes the look off again (the carving stays). Granite pieces (die, base...)
    /// and pictures are left alone.
    /// </summary>
    internal static class FillsRelief
    {
        public const string Tag = "DeepCarveRelief";
        public const string PartTag = "DeepCarveReliefPart";
        internal const string DepthKey = "fills.relief-depth";
        internal const string ShadowKey = "fills.relief-shadow";

        public static bool IsRelief(Shape s) => ToolKit.GetTag(s, Tag) == "1";

        internal static void Run(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the emblem or panel to carve in bas-relief first.");
            var top = FillsSpecial.TopLevel(sel);
            if (top.Count == 0) throw new ToolStop("Select the emblem or panel to carve in bas-relief first.");
            if (top.All(IsRelief))
            {
                if (!ToolDialogs.Confirm("Bas-relief look", "Take the bas-relief look off the selection? The carving itself stays.", "Take it off", "Cancel")) return;
                Remove(top);
                return;
            }
            double depth = ToolSettings.Number(DepthKey, 0.05);
            if (depth <= 0) depth = 0.05;
            if (a.Ctrl)
            {
                var def = ToolCatalog.Setting(DepthKey);
                var typed = ToolDialogs.AskNumber("Bas-relief look", "How far does the carving stand out (shadow offset)?", depth, "in", def?.Min ?? 0.005, def?.Max ?? 0.5);
                if (typed == null) return;
                depth = typed.Value;
                ToolSettings.SetNumber(DepthKey, depth);
            }
            int shadowK = (int)Math.Round(Math.Max(10, Math.Min(100, ToolSettings.Number(ShadowKey, 70))));

            // granite pieces (die, base...) are never wrapped: their StaticID is what joints and riders follow
            var pieces = new HashSet<int>(FillsPerPiece.PieceIds(ToolKit.Doc, ToolKit.Doc.ActivePage));
            var made = new List<Shape>();
            int locked = 0, skipped = 0, skippedPieces = 0, pictures = 0;
            ToolKit.Run("Bas-relief look", d =>
            {
                foreach (var s in top)
                {
                    if (IsRelief(s)) { skipped++; continue; }
                    if (!FillsSpecial.Editable(s)) { locked++; continue; }
                    int id = 0;
                    try { id = s.StaticID; } catch { }
                    if (pieces.Contains(id)) { skippedPieces++; continue; }
                    if (!HasDrawing(s)) { pictures++; continue; }
                    try { made.Add(Build(s, depth, shadowK)); }
                    catch (Exception ex) { skipped++; Log.Write("tools: bas-relief skipped an object: " + ex.Message); }
                }
            });
            Log.Write("tools: bas-relief on " + made.Count + " objects, depth " + ToolDialogs.Num(depth) + " in");
            var notes = new List<string>();
            if (skippedPieces > 0) notes.Add(FillsActions.Shapes(skippedPieces) + " left alone: granite pieces (die, base...) can't take the bas-relief look. Select the emblem or panel only.");
            if (pictures > 0) notes.Add(FillsActions.Shapes(pictures) + " left alone: pictures can't take the bas-relief look. Trace the picture first (Bitmaps > Outline Trace).");
            if (locked > 0) notes.Add(FillsActions.Shapes(locked) + " locked, left as they were.");
            if (skipped > 0) notes.Add(FillsActions.Shapes(skipped) + " left as they were (already bas-relief, or could not be copied).");
            if (made.Count == 0) throw new ToolStop(notes.Count > 0 ? string.Join("\n", notes) : "Nothing in the selection could take the bas-relief look.");
            try
            {
                var range = ToolKit.App.CreateShapeRange();
                foreach (var g in made) range.Add(g);
                range.CreateSelection();
            }
            catch { }
            if (notes.Count > 0)
                ToolDialogs.Info("Bas-relief look", FillsActions.Shapes(made.Count) + " carved in bas-relief.\n" + string.Join("\n", notes));
        }

        // true when the object has something other than pictures and an outline letter's hidden words
        private static bool HasDrawing(Shape s)
        {
            foreach (var leaf in ToolKit.Leaves(s))
            {
                if (FillsSpecial.IsBitmap(leaf) || EngravingTypes.PartOf(leaf) == "letters") continue;
                return true;
            }
            return false;
        }

        // shadow far (soft), shadow near, light far (soft), light near, then the carving on top
        private static Shape Build(Shape s, double depth, int shadowK)
        {
            var parts = new List<Shape>();
            try
            {
                parts.Add(Copy(s, depth, -depth, ToolKit.Gray(shadowK), 55, "shadow"));
                parts.Add(Copy(s, depth / 2, -depth / 2, ToolKit.Gray(shadowK), 15, "shadow"));
                parts.Add(Copy(s, -depth, depth, ToolKit.Gray(0), 65, "light"));
                parts.Add(Copy(s, -depth / 2, depth / 2, ToolKit.Gray(0), 35, "light"));
            }
            catch
            {
                foreach (var p in parts) { try { p.Delete(); } catch { } }
                throw;
            }
            Shape g;
            try
            {
                foreach (var p in parts) p.OrderBackOf(s);
                var range = ToolKit.App.CreateShapeRange();
                range.Add(s);
                foreach (var p in parts) range.Add(p);
                g = range.Group();
            }
            catch
            {
                // not grouped (e.g. the object sits inside a PowerClip): no stray shadow copies are left behind
                foreach (var p in parts) { try { p.Delete(); } catch { } }
                throw;
            }
            try { g.Name = "Bas-relief"; } catch { }
            ToolKit.SetTag(g, Tag, "1");
            EngravingTypes.SetLook(g, EngravingTypes.BasRelief);
            return g;
        }

        private static Shape Copy(Shape s, double dx, double dy, Color color, int transparency, string part)
        {
            var c = s.Duplicate(dx, dy);
            // pictures can't take a flat shadow color, and an outline letter's hidden words are not drawn: leave them out
            foreach (var leaf in ToolKit.Leaves(c).ToList())
            {
                if (ReferenceEquals(leaf, c)) continue;
                if (FillsSpecial.IsBitmap(leaf) || EngravingTypes.PartOf(leaf) == "letters")
                {
                    try { leaf.Locked = false; leaf.Delete(); } catch (Exception ex) { Log.Write("tools: bas-relief copy part not removed: " + ex.Message); }
                }
            }
            // live text becomes curves, so a copy is never read as lettering
            foreach (var leaf in ToolKit.Leaves(c).ToList())
            {
                bool text = false;
                try { text = leaf.Type == cdrShapeType.cdrTextShape; } catch { }
                if (!text) continue;
                try { leaf.Locked = false; leaf.ConvertToCurves(); } catch (Exception ex) { Log.Write("tools: bas-relief copy text not converted: " + ex.Message); }
            }
            foreach (var leaf in ToolKit.Leaves(c))
            {
                try { leaf.Locked = false; } catch { }
                try { if (leaf.CanHaveFill && leaf.Fill.Type != cdrFillType.cdrNoFill) leaf.Fill.ApplyUniformFill(color); } catch { }
                try { if (leaf.CanHaveOutline && leaf.Outline.Type != cdrOutlineType.cdrNoOutline) leaf.Outline.Color.CopyAssign(color); } catch { }
                try { leaf.Transparency.ApplyNoTransparency(); } catch { }
            }
            // a copy never carries the carving's own marks (lettering, granite, piece, panel, engraving...), at any depth;
            // every shape in it is a relief part and left off plots
            foreach (var x in Tree(c))
            {
                Strip(x);
                ToolKit.SetTag(x, PartTag, part);
                ToolKit.SetTag(x, PlotDraw.Tag, "omit");
            }
            if (transparency > 0)
            {
                try { c.Transparency.ApplyUniformTransparency(transparency); }
                catch
                {
                    foreach (var leaf in ToolKit.Leaves(c)) { try { leaf.Transparency.ApplyUniformTransparency(transparency); } catch { } }
                }
            }
            try { c.Name = part == "shadow" ? "Bas-relief shadow" : "Bas-relief light"; } catch { }
            return c;
        }

        // the shape and every shape inside it (groups too)
        private static List<Shape> Tree(Shape s)
        {
            var list = new List<Shape> { s };
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (!group) return list;
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids) list.AddRange(Tree(c));
            return list;
        }

        // DeepCarve marks a copy must not carry (the known ones, in case the shape's tag list can't be read)
        private static readonly string[] KnownTags =
        {
            FillsGranite.TagName, EngravingTypes.Tag, EngravingByColor.ByTag, EngravingTypes.PartTag, EngravingTypes.PaintTag, EngravingTypes.LookTag,
            FillsFinishes.Tag, Pieces.PieceTag, FillsPerPiece.RoleTag, PanelsBuilder.Tag, Tag, FillsEtch.Tag, FillsEtch.PartTag,
            "DeepCarveShape", "DeepCarveInsert", "DeepCarveInsertPart", "DeepCarvePanelId", "DeepCarvePanelKind", "DeepCarvePanelLine",
            "DeepCarvePanelRing", "DeepCarvePanelShape", "DeepCarvePanelEdges", "DeepCarveLetterStyle", "DeepCarveEngraveFace",
            "DeepCarveBand", "DeepCarveBandBox", "DeepCarveMolding", "DeepCarveOutlineEdit", "DeepCarveLotPiece", "DeepCarveThickness",
            BandModel.Tag, BandModel.PartTag, BandSection.Tag
        };

        // removes every DeepCarve tag from one shape
        private static void Strip(Shape s)
        {
            var drop = new List<KeyValuePair<string, int>>();
            try
            {
                var props = s.Properties;
                int n = props.Count;
                for (int i = 0; i <= n; i++)
                {
                    try
                    {
                        props.Description(i, out string name, out int id);
                        if (name != null && name.StartsWith("DeepCarve", StringComparison.Ordinal)) drop.Add(new KeyValuePair<string, int>(name, id));
                    }
                    catch { }
                }
            }
            catch { }
            foreach (var p in drop.Distinct()) { try { if (s.Properties.Exists(p.Key, p.Value)) s.Properties.Delete(p.Key, p.Value); } catch { } }
            foreach (var t in KnownTags) ToolKit.SetTag(s, t, null);
        }

        private static void Remove(List<Shape> groups)
        {
            int done = 0;
            ToolKit.Run("Take the bas-relief look off", d =>
            {
                foreach (var g in groups)
                {
                    if (!FillsSpecial.Editable(g)) continue;
                    var kids = new List<Shape>();
                    try { foreach (Shape c in g.Shapes) kids.Add(c); } catch { }
                    foreach (var c in kids)
                        if (ToolKit.GetTag(c, PartTag) != null) { try { c.Delete(); } catch (Exception ex) { Log.Write("tools: bas-relief copy not removed: " + ex.Message); } }
                    ToolKit.SetTag(g, Tag, null);
                    EngravingTypes.SetLook(g, null);
                    if (EngravingTypes.BasRelief.Equals(EngravingTypes.Of(g), StringComparison.OrdinalIgnoreCase)) EngravingTypes.Set(g, null);   // made before the look tag
                    try { g.Ungroup(); } catch { }
                    done++;
                }
            });
            if (done == 0) throw new ToolStop("The selection is locked (or on a locked layer). Unlock it first.");
        }
    }
}
