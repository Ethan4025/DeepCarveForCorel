using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>How many of the selected shapes a window change reached.</summary>
    internal sealed class WindowDone
    {
        public int Done, Total, Locked;
        public string Note;
        public string Changed => WindowKinds.Changed(Done, Total);
    }

    /// <summary>
    /// The DeepCarve window's no-dialog versions of tools that ask in a dialog today (build plan 3.4): piece type,
    /// engraving type, panel kind, font set, lettering role, Contour with Keep the original, raised letters that take the
    /// stone's granite, and the panel finish lock. Each is ONE undo step named "DeepCarve: &lt;field&gt;", built from the same
    /// functions the dialog tools use, so the result is the same. They live here for now; moving them next to their tools
    /// is an optional later step (docs\DeepCarveWindow_Integration_Todo.md, section 11).
    /// </summary>
    internal static class WindowQuiet
    {
        public static string Undo(string field) => "DeepCarve: " + WindowAllow.Label(field);

        private static List<Shape> Top(ShapeRange sel)
        {
            var list = new List<Shape>();
            if (sel == null) return list;
            foreach (Shape s in sel) list.Add(s);
            return list;
        }

        // ------------------------------------------------------------------ granite piece

        /// <summary>Piece type (and thickness: null keeps it, or uses the type's typical one when the piece has none).</summary>
        public static WindowDone SetPieceType(ShapeRange sel, string roleName, double? thickness)
        {
            var role = PieceRoles.Find(roleName) ?? throw new ToolStop("\"" + roleName + "\" is not a piece type.");
            var shapes = Top(sel);
            var r = new WindowDone { Total = shapes.Count };
            ToolKit.Run(Undo("piece.type"), d =>
            {
                foreach (var s in shapes)
                {
                    if (ToolKit.IsLockedOrLayer(s)) { r.Locked++; continue; }
                    if (!PieceRoles.CanHaveRole(s)) continue;
                    try
                    {
                        double? use = thickness > 0 ? thickness : PieceRoles.ThicknessOf(s).HasValue ? (double?)null : (role.Thickness > 0 ? role.Thickness : (double?)null);
                        PieceRoles.Set(s, role, use);
                        r.Done++;
                    }
                    catch (Exception ex) { Log.Write("window: piece type not set: " + ex.Message); }
                }
            });
            if (r.Done == 0) throw new ToolStop("None of the selected shapes can have a piece type (text, joint lines, bands and locked shapes can't).");
            return r;
        }

        /// <summary>Thickness (front to back) of the selected pieces; a piece with no type gets "Tablet"'s place in the list only as a tag.</summary>
        public static WindowDone SetThickness(ShapeRange sel, double thickness)
        {
            var shapes = Top(sel);
            var r = new WindowDone { Total = shapes.Count };
            ToolKit.Run(Undo("piece.thickness"), d =>
            {
                foreach (var s in shapes)
                {
                    if (ToolKit.IsLockedOrLayer(s)) { r.Locked++; continue; }
                    if (!PieceRoles.CanHaveRole(s)) continue;
                    var role = PieceRoles.Get(s);
                    if (role != null) PieceRoles.Set(s, role, thickness);
                    else ToolKit.SetTag(s, PieceRoles.ThicknessTag, Math.Round(thickness, 4).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture));
                    r.Done++;
                }
            });
            if (r.Done == 0) throw new ToolStop("None of the selected shapes can take a thickness.");
            return r;
        }

        // ------------------------------------------------------------------ engraving type (Cut tab)

        /// <summary>
        /// Engraving type with its finish shade, as Set engraving type does with "Also give it the matching finish shade" on.
        /// Outline types build their outline letters (no dialog: the shop's band width). Round raised and Square raised take
        /// the granite of the stone they sit on (owner, 2026-12-06: in version 1).
        /// </summary>
        public static WindowDone SetEngravingType(ShapeRange sel, string type)
        {
            type = EngravingTypes.Canonical(type);
            if (!EngravingTypes.All.Any(t => t.Equals(type, StringComparison.OrdinalIgnoreCase)))
                throw new ToolStop("\"" + type + "\" is not an engraving type.");
            ToolSettings.SetText("lettering.engrave-last", type);
            var objects = Top(sel).Where(s => !Proofs.ProofInfoBar.IsInfoBar(s)).ToList();
            var r = new WindowDone { Total = objects.Count };
            if (EngravingTypes.IsOutline(type))
            {
                double width = ToolSettings.Number(EngravingOutline.BandKey);
                if (width <= 0) width = 0.10;
                var res = ToolKit.Run(Undo("text.cut"), d => EngravingOutline.Build(objects, type, width, false));
                r.Done = res.Built;
                if (res.Built == 0) throw new ToolStop("Nothing in the selection can take an outline. Select text or letters in curves that are not locked.");
                if (res.Thin > 0) r.Note = res.Thin + (res.Thin == 1 ? " letter is" : " letters are") + " too thin for the band and became all band.";
                return r;
            }
            bool raised = type == EngravingTypes.RoundRaised || type == EngravingTypes.SquareRaised;
            int granite = 0, noStone = 0;
            ToolKit.Run(Undo("text.cut"), d =>
            {
                List<Shape> stones = raised ? Stones(d.ActivePage) : null;
                foreach (var s in objects)
                {
                    if (ToolKit.IsLocked(s)) { r.Locked++; continue; }
                    var target = EngravingOutline.IsResult(s) ? EngravingOutline.Unwrap(s) : s;
                    if (target == null) continue;
                    EngravingTypes.Set(target, type);
                    if (raised)
                    {
                        if (RaisedGranite(target, stones)) granite++; else noStone++;
                    }
                    else EngravingTypes.ApplyLook(target, type);
                    r.Done++;
                }
            });
            if (r.Done == 0) throw new ToolStop("Nothing in the selection could be marked. Select objects that are not locked.");
            if (raised && noStone > 0)
                r.Note = noStone == r.Done ? "No granite stone was found under the letters: they keep their color." : noStone + " of " + r.Done + " sit on no granite stone and keep their color.";
            Log.Write("window: engraving type " + type + " on " + r.Done + (raised ? ", granite on " + granite : ""));
            return r;
        }

        // the granite stones of a page (stone parts with a granite tag), for raised letters
        internal static List<Shape> Stones(Page page)
        {
            var list = new List<Shape>();
            try
            {
                foreach (var s in FillsGranite.PageShapes(page))
                {
                    try
                    {
                        if (s.Type == cdrShapeType.cdrTextShape) continue;
                        var tag = FillsGranite.ReadTag(s);
                        if (tag?.Key != null && FillsGranite.IsStonePart(s)) list.Add(s);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Log.Write("window: stones not found: " + ex.Message); }
            return list;
        }

        /// <summary>The granite of the smallest stone under the middle of the letters, or null when none.</summary>
        internal static Granite StoneUnder(Shape letters, List<Shape> stones)
        {
            double cx = letters.CenterX, cy = letters.CenterY;
            int own = 0;
            try { own = letters.StaticID; } catch { }
            Shape best = null;
            double bestArea = double.MaxValue;
            foreach (var st in stones ?? new List<Shape>())
            {
                try { if (st.StaticID == own) continue; } catch { }
                if (cx < st.LeftX || cx > st.RightX || cy < st.BottomY || cy > st.TopY) continue;
                double area = st.SizeWidth * st.SizeHeight;
                if (area < bestArea) { bestArea = area; best = st; }
            }
            if (best == null) return null;
            return FillsLibrary.Find(FillsGranite.ReadTag(best)?.Key);
        }

        /// <summary>
        /// "Letters show the stone's granite" on raised letters: on puts the stone's granite on them (polished face), off
        /// gives them their engraving type's usual look again. One undo step.
        /// </summary>
        public static WindowDone SetRaisedGranite(ShapeRange sel, bool on)
        {
            var objects = Top(sel).Where(s => { try { var t = EngravingTypes.Of(s); return t == EngravingTypes.RoundRaised || t == EngravingTypes.SquareRaised; } catch { return false; } }).ToList();
            if (objects.Count == 0) throw new ToolStop("Select raised letters (Round raised or Square raised) first.");
            var r = new WindowDone { Total = objects.Count };
            int noStone = 0;
            ToolKit.Run(Undo("text.raisedGranite"), d =>
            {
                var stones = on ? Stones(d.ActivePage) : null;
                foreach (var s in objects)
                {
                    if (ToolKit.IsLocked(s)) { r.Locked++; continue; }
                    if (on) { if (RaisedGranite(s, stones)) r.Done++; else noStone++; }
                    else { EngravingTypes.ApplyLook(s, EngravingTypes.Of(s)); r.Done++; }
                }
            });
            if (on && r.Done == 0) throw new ToolStop("No granite stone was found under the letters. Give the stone a granite first.");
            if (noStone > 0) r.Note = noStone + " of " + r.Total + " sit on no granite stone and keep their color.";
            return r;
        }

        /// <summary>Raised letters show the granite of the smallest stone under their middle (polished face). False when none.</summary>
        internal static bool RaisedGranite(Shape letters, List<Shape> stones)
        {
            try
            {
                var g = StoneUnder(letters, stones);
                if (g == null) return false;
                var f = GraniteFinish.Polish;
                int k = FillsFinish.K(f);
                bool done = false;
                foreach (var leaf in ToolKit.Leaves(letters))
                {
                    if (ToolKit.IsLocked(leaf)) continue;
                    try
                    {
                        FillsGranite.GrayTo(leaf, k);
                        var tag = new GraniteTag { Key = g.Key, Name = g.Name, Finish = f.ToString(), K = k };
                        if (FillsGranite.Put(leaf, g, f, tag, null)) { FillsGranite.WriteTag(leaf, tag); done = true; }
                        try { if (leaf.CanHaveOutline) leaf.Outline.SetNoOutline(); } catch { }
                    }
                    catch (Exception ex) { Log.Write("window: raised letter granite not put on: " + ex.Message); }
                }
                if (done) { try { FillsGranite.MarkDoc(letters.Page.Parent.Parent); } catch { } }
                return done;
            }
            catch (Exception ex) { Log.Write("window: raised letters: " + ex.Message); return false; }
        }

        // ------------------------------------------------------------------ lettering

        /// <summary>Marks the lettering with a role only (owner: no font change). "names" marks a line of dates as dates.</summary>
        public static WindowDone TagRole(ShapeRange sel, string role)
        {
            if (!WindowCounts.Roles.Contains(role)) throw new ToolStop("Pick Family name, Names and dates or Epitaph.");
            var shapes = Top(sel);
            var r = new WindowDone { Total = shapes.Count };
            ToolKit.Run(Undo("text.role"), d =>
            {
                foreach (var s in shapes)
                {
                    if (ToolKit.IsLockedOrLayer(s)) { r.Locked++; continue; }
                    LetterRole lr = role == "family" ? LetterRole.FamilyName : role == "epitaph" ? LetterRole.Epitaph : LetterRole.Names;
                    if (lr == LetterRole.Names)
                    {
                        try { if (ToolKit.IsText(s) && LetteringRoles.IsDate(TextGeometry.Words(s))) lr = LetterRole.Dates; } catch { }
                    }
                    LetteringRoles.Tag(s, lr);
                    r.Done++;
                }
            });
            return r;
        }

        /// <summary>A font set on the selected lettering, each line by its role (tag, else the usual guess), letter heights kept.</summary>
        public static WindowDone ApplyFontSet(ShapeRange sel, string setName)
        {
            var sets = LetteringData.FontSets();
            var set = sets.FirstOrDefault(s => s.Name.Equals((setName ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                      ?? throw new ToolStop("There is no font set called \"" + setName + "\".");
            var texts = new List<Shape>();
            foreach (Shape s in sel) { try { texts.AddRange(ToolKit.Leaves(s).Where(ToolKit.IsText)); } catch { } }
            if (texts.Count == 0) throw new ToolStop("Font sets work on text that is not yet converted to curves.");
            var lines = ToolKit.Look(d => LetteringRoles.Guess(texts));
            if (lines.Count == 0) throw new ToolStop("The selected text has no letters.");
            ToolSettings.SetText("lettering.font-set-last", set.Name);
            int skipped = 0;
            int done = ToolKit.Run(Undo("text.fontSet"), d => LetteringRoles.Apply(lines, set, true, out skipped));
            var r = new WindowDone { Done = done, Total = done + skipped };
            var missing = set.Fonts().Where(f => !LetteringFonts.Installed(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (missing.Count > 0) r.Note = "Not installed on this computer: " + string.Join(", ", missing) + ".";
            if (done == 0 && skipped == 0) throw new ToolStop("No line was changed: every line was left as it is.");
            return r;
        }

        // ------------------------------------------------------------------ panel

        public static WindowDone SetPanelKind(ShapeRange sel, string kind)
        {
            if (kind != null && !PanelUnit.IsKind(kind)) throw new ToolStop("Pick Family, Names or Epitaph.");
            // a sunk panel's shadow stands for its panel (review, round 6, 2026-12-09)
            var shapes = PanelsModel.WithoutShadows(Top(sel)).Where(s => !PanelsText.IsText(s) && PanelsModel.PieceOf(s) != "ring").ToList();
            if (shapes.Count == 0) throw new ToolStop("Select the panel shape, not its lettering or its lines.");
            if (shapes.Any(s => { try { return s.Type == cdrShapeType.cdrGroupShape; } catch { return true; } }))
                throw new ToolStop("Select the panel shape itself, not a group. Ungroup it first (Ctrl+U).");
            PanelsModel.CheckUnlocked(shapes);
            var r = new WindowDone { Total = shapes.Count };
            ToolKit.Run(Undo("panel.kind"), d =>
            {
                foreach (var s in shapes)
                {
                    ToolKit.SetTag(s, PanelUnit.KindTag, kind);
                    if (kind != null)
                    {
                        var w = PanelsModel.KeptWidth(s) ?? PanelsModel.LineWidth(s);
                        if (w.HasValue) PanelsModel.KeepWidth(s, w.Value);
                    }
                    r.Done++;
                }
            });
            return r;
        }

        /// <summary>
        /// A finish on a panel. Locked (the default): the whole panel, its lines and sections. Unlocked: only the picked
        /// section of a double outline (what is selected). One undo step (FillsActions.SetFinish); the selection is put back.
        /// </summary>
        public static string PanelFinish(GraniteFinish f, bool wholePanel)
        {
            var doc = ToolKit.Doc;
            var sel = ToolKit.Selection(1, "Select the panel first.");
            var before = ToolKit.App.CreateShapeRange();
            foreach (Shape s in sel) { try { before.Add(s); } catch { } }
            // a sunk panel's shadow never takes a finish: it stands for its panel (review, round 6, 2026-12-09)
            bool shadows = false;
            foreach (Shape s in sel) { try { if (PanelsBuilder.IsShadow(s)) shadows = true; } catch { } }
            var picked = shadows ? PanelsModel.WithoutShadows(sel.Cast<Shape>()) : null;
            if (picked != null && picked.Count == 0) throw new ToolStop("Select the panel, not its shadow.");
            if (wholePanel)
            {
                var all = ToolKit.App.CreateShapeRange();
                var seen = new HashSet<int>();
                void Add(Shape s) { try { if (seen.Add(s.StaticID)) all.Add(s); } catch { } }
                foreach (Shape s in picked ?? sel.Cast<Shape>().ToList())
                {
                    Add(s);
                    try
                    {
                        if (!PanelsModel.IsPiece(s)) continue;
                        var unit = PanelsModel.UnitOf(s, PanelsModel.UnitsNear(s));
                        if (unit == null) continue;
                        if (unit.Panel != null) Add(unit.Panel);
                        foreach (var ring in unit.Rings) Add(ring);
                    }
                    catch { }
                }
                all.CreateSelection();
            }
            else if (picked != null)
            {
                var only = ToolKit.App.CreateShapeRange();
                foreach (var s in picked) { try { only.Add(s); } catch { } }
                only.CreateSelection();
            }
            try { return FillsActions.SetFinish(f, out _); }
            finally { try { if (wholePanel || picked != null) before?.CreateSelection(); } catch { } }
        }

        // ------------------------------------------------------------------ Contour (no dialog, Keep the original)

        /// <summary>
        /// Contour with the window's values (remembered for next time, as the Contour dialog does): a minus size shrinks.
        /// Keep the original leaves the shapes and adds the contoured copies. One undo step.
        /// </summary>
        public static WindowDone Contour(ShapeRange sel, double size, bool holes, string corner, bool keep)
        {
            double max = ToolCatalog.Setting("lines.bolder")?.Max ?? 0.5;
            var bad = WindowContour.CheckSize(size, max);
            if (bad != null) throw new ToolStop(bad);
            corner = WindowContour.Corner(corner);
            ToolSettings.RememberNumber(LinesTools.ContourLastKey, size);
            ToolSettings.RememberFlag(LinesTools.ContourHolesKey, holes);
            ToolSettings.RememberText(LinesTools.ContourCornerKey, corner);
            ToolSettings.RememberFlag(WindowContour.KeepKey, keep);
            bool inward = size < 0;
            double by = Math.Abs(size);
            // the same rules as the toolbar's Contour (LinesGeometry.ContourAll)
            var n = ToolKit.Run(Undo("contour.size"), d => LinesGeometry.ContourAll(sel, by, !inward, corner, holes, keep));
            var r = new WindowDone { Total = n.Total, Done = n.Done, Locked = n.Locked };
            int kept = n.Kept;
            Log.Write("window: contour " + (inward ? "-" : "+") + WindowUnits.Format(by, WindowUnits.Inch) + (holes ? " holes" : " outside only") + " " + corner + (keep ? " keep" : "") + " on " + r.Done + ", kept " + kept);
            if (r.Done == 0 && kept == 0) throw new ToolStop(LinesGeometry.ContourNothing(n));
            if (kept > 0) r.Note = kept + (kept == 1 ? " piece" : " pieces") + " could not be " + (inward ? "shrunk (too thin)" : "grown") + " and " + (kept == 1 ? "was" : "were") + " left as before.";
            return r;
        }

        // ------------------------------------------------------------------ nodes (Shape tool)

        /// <summary>Node type, join, break, straight or curved on the nodes picked with the Shape tool.</summary>
        public static string Nodes(ShapeRange sel, string op)
        {
            if (sel == null || sel.Count != 1) throw new ToolStop("Select one curve, then pick nodes with the Shape tool.");
            var s = sel[1];
            if (!LinesGeometry.IsCurve(s)) throw new ToolStop("Pick nodes with the Shape tool on a curve (convert the shape to curves first: Ctrl+Q).");
            NodeRange nodes = null;
            try { nodes = s.Curve.Selection(); } catch { }
            if (nodes == null || nodes.Count == 0) throw new ToolStop("Pick nodes with the Shape tool first.");
            // refusals come before the undo step starts (no empty step), and each step is named after what it does
            var done = NodeWord(op) ?? throw new ToolStop("Unknown node button.");
            if (op == "join" && nodes.Count != 2) throw new ToolStop("Pick the two open ends to join.");
            ToolKit.Run(NodeUndo(op), d =>
            {
                switch (op)
                {
                    case "cusp": nodes.SetType(cdrNodeType.cdrCuspNode); break;
                    case "smooth": nodes.SetType(cdrNodeType.cdrSmoothNode); break;
                    case "symmetric": nodes.SetType(cdrNodeType.cdrSymmetricalNode); break;
                    case "break": nodes.BreakApart(); break;
                    case "straight": nodes.SegmentRange.SetType(cdrSegmentType.cdrLineSegment); break;
                    case "curved": nodes.SegmentRange.SetType(cdrSegmentType.cdrCurveSegment); break;
                    case "join": nodes.FirstNode.JoinWith(nodes.LastNode); break;
                }
            }, fast: false);
            return done;
        }

        /// <summary>The word a node button reports ("Cusp", "Join"...), or null for an unknown button.</summary>
        internal static string NodeWord(string op)
        {
            switch (op)
            {
                case "cusp": return "Cusp";
                case "smooth": return "Smooth";
                case "symmetric": return "Symmetric";
                case "break": return "Break";
                case "straight": return "Straight";
                case "curved": return "Curved";
                case "join": return "Join";
                default: return null;
            }
        }

        /// <summary>
        /// The undo step of a node button: the three node types are "DeepCarve: Node type"; Join, Break, Straight and
        /// Curved are named after themselves.
        /// </summary>
        internal static string NodeUndo(string op)
        {
            switch (op)
            {
                case "join": return Undo("lines.join");
                case "break": return Undo("lines.break");
                case "straight": case "curved": return "DeepCarve: " + NodeWord(op);
                default: return Undo("lines.nodeType");
            }
        }
    }
}
