using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// One-click lettering presets (Lettering drop-down, section "Engraving"). Each marks the lettering with its cut
    /// type (DeepCarveEngrave, listed on the proof) and gives it the look:
    ///   V sunk          lettering (cut) gray (K100) and a chisel bevel, so it reads V-cut on the proof (Sandblast sunk
    ///                   was the same cut and was merged into it, 2026-12-06);
    ///   Double outline  a deep (K100) outline band around a polished letter (on a steeled panel) or around a dusted
    ///                   letter (on the polished face);
    ///   Polished edge   a deep letter (K100) with a polished border, for a steeled panel;
    /// The outline presets are built by the outline letter code (EngravingOutline): one group with the band, the
    /// inside and the original lettering hidden at the back, so running a preset again on the group rebuilds it.
    /// "DeepCarveLetterStyle" on such a group says which way it was built (e.g. "dusted letter"; groups built before 2026-12-06 say "steeled letter", before 2026-12-05 "frosted letter").
    /// </summary>
    internal static class LetteringPresets
    {
        // the cut-type names come from EngravingTypes only (one spelling: a rename there reaches the presets too)
        public const string VSunk = EngravingTypes.VSunk;
        public const string DoubleOutline = EngravingTypes.DoubleOutline;
        public const string PolishedEdge = EngravingTypes.PolishedEdge;
        public const string DustedEdge = EngravingTypes.DustedEdge;
        public const string PolishedInlaid = EngravingTypes.PolishedInlaid;
        public const string StyleTag = "DeepCarveLetterStyle";

        private static int Deep => FillsFinish.K(GraniteFinish.Lettering);
        private static int Polish => FillsFinish.K(GraniteFinish.Polish);
        /// <summary>The steeled panel around polished letters (Shift on the outline presets).</summary>
        private static int Frost => FillsFinish.K(GraniteFinish.Frost);
        /// <summary>A dusted letter's own shade (Dusted finish, since 2026-12-06; it was the Steeled shade before).</summary>
        private static int Dusted => FillsFinish.K(GraniteFinish.Dusted);

        // ------------------------------------------------------------ solid presets

        /// <summary>V sunk (with the chisel bevel): the cut type and the lettering (cut) gray (K100).</summary>
        internal static void Solid(ToolArgs a, string type, bool bevel)
        {
            var sel = ToolKit.Selection(1, "Select the lettering first.");
            var objects = Lettering(sel, out int skipped);
            if (objects.Count == 0) throw new ToolStop(skipped > 0 ? OnlyStone : "Select the lettering first (the proof info bar is never changed).");
            int marked = 0, locked = 0, failed = 0, unpainted = 0;
            var targets = new List<Shape>();
            ToolKit.Run(type, d =>
            {
                foreach (var s in objects)
                {
                    if (ToolKit.IsLocked(s) || LayerLocked(s)) { locked++; continue; }
                    var target = HasLetters(s) ? EngravingOutline.Unwrap(s) : s;
                    if (target == null) continue;
                    ToolKit.SetTag(target, StyleTag, null);
                    EngravingTypes.Set(target, type);
                    if (Paint(target, Deep) > 0) unpainted++;
                    targets.Add(target);
                    marked++;
                }
                if (bevel && targets.Count > 0)
                {
                    var range = ToolKit.App.CreateShapeRange();
                    foreach (var t in targets) range.Add(t);
                    TextGeometry.Bevel(range, out failed);
                }
            });
            Log.Write("lettering: " + type + " on " + marked + " objects, locked " + locked + ", bevel failed " + failed + ", gray refused " + unpainted);
            if (marked == 0) throw new ToolStop("Nothing in the selection could be marked " + type + ". Select lettering that is not locked.");
            Select(targets);
            var notes = new List<string>();
            if (locked > 0) notes.Add(ToolKit.Count(locked, "locked object") + " left as " + (locked == 1 ? "it was." : "they were."));
            if (skipped > 0) notes.Add(SkippedNote(skipped));
            if (unpainted > 0) notes.Add(ToolKit.Count(unpainted, "object") + " kept " + (unpainted == 1 ? "its" : "their") + " old color (CorelDRAW would not change it); " + (unpainted == 1 ? "it is" : "they are") + " marked " + type + " all the same.");
            if (failed > 0) notes.Add(ToolKit.Count(failed, "object") + " could not take the chisel bevel (the V-cut look); " + (failed == 1 ? "it is" : "they are") + " marked " + type + " all the same.");
            if (notes.Count > 0) ToolDialogs.Info(type, string.Join("\n\n", notes));
        }

        // ------------------------------------------------------------ outline presets

        /// <summary>How one outline preset paints its parts.</summary>
        private sealed class Look
        {
            public string Type, Style;
            public int Band, Inside;
            public bool PanelFrost;
        }

        internal static void DoubleOutlinePolished(ToolArgs a) =>
            Outlined(a, new Look { Type = DoubleOutline, Style = "polished letter", Band = Deep, Inside = Polish, PanelFrost = a.Shift }, "Double outline (polished letter)");

        internal static void DoubleOutlineFrosted(ToolArgs a) =>
            Outlined(a, new Look { Type = DoubleOutline, Style = "dusted letter", Band = Deep, Inside = Dusted }, "Double outline (dusted letter)");

        internal static void PolishedEdgeLetter(ToolArgs a) =>
            Outlined(a, new Look { Type = PolishedEdge, Style = "deep letter", Band = Polish, Inside = Deep, PanelFrost = a.Shift }, "Polished edge");

        private static void Outlined(ToolArgs a, Look look, string title)
        {
            var width = Width(a, title);
            if (width == null) return;
            var sel = ToolKit.Selection(1, "Select the lettering first (text or letters in curves).");
            var objects = Lettering(sel, out int skipped);
            if (objects.Count == 0) throw new ToolStop(skipped > 0 ? OnlyStone : "Select the lettering first (text or letters in curves).");
            EngravingOutline.Result r = null;
            int panels = 0;
            ToolKit.Run(title, d =>
            {
                var sources = Sources(objects, out _);
                r = EngravingOutline.Build(sources, EngravingTypes.DustedOutline, width.Value, false);
                foreach (var g in r.Groups) Restyle(g, look);
                if (look.PanelFrost) panels = FrostPanels(r.Groups);
            });
            Finish(r, title, width.Value, look.PanelFrost, panels, null, skipped);
        }

        // (Outline that fits the spot, FitsSpot, was removed in toolbar round 2, owner 2026-12-06)

        // ------------------------------------------------------------ helpers

        /// <summary>The outline band width (Ctrl: ask it first and keep it). Null when cancelled.</summary>
        private static double? Width(ToolArgs a, string title)
        {
            double width = ToolSettings.Number(EngravingOutline.BandKey, 0.10);
            if (width <= 0) width = 0.10;
            if (!a.Ctrl) return width;
            var def = ToolCatalog.Setting(EngravingOutline.BandKey);
            var typed = ToolDialogs.AskNumber(title, "How wide should the outline band be?", width, "in", def?.Min ?? 0.01, def?.Max ?? 1);
            if (typed == null) return null;
            ToolSettings.SetNumber(EngravingOutline.BandKey, typed.Value);
            return typed.Value;
        }

        /// <summary>The lettering to outline: outline letters and preset groups are taken apart first (inside the undo step).</summary>
        private static List<Shape> Sources(List<Shape> objects, out int locked)
        {
            locked = 0;
            var list = new List<Shape>();
            foreach (var s in objects)
            {
                if (ToolKit.IsLocked(s) || LayerLocked(s)) { locked++; continue; }
                if (HasLetters(s))
                {
                    var letters = EngravingOutline.Unwrap(s);
                    if (letters != null) { ToolKit.SetTag(letters, StyleTag, null); list.Add(letters); }
                    continue;
                }
                list.Add(s);
            }
            return list;
        }

        /// <summary>Repaints an outline group's band and inside and marks it with the preset.</summary>
        private static void Restyle(Shape group, Look look)
        {
            foreach (var part in ToolKit.Leaves(group))
            {
                var p = EngravingTypes.PartOf(part);
                if (p == "band") Paint(part, look.Band);
                else if (p == "inside") Paint(part, look.Inside);
            }
            EngravingTypes.Set(group, look.Type);
            ToolKit.SetTag(group, StyleTag, look.Style);
            try { group.Name = look.Type + (look.Style != null ? " (" + look.Style + ")" : ""); } catch { }
        }

        /// <summary>Frosts the panel each group lies in (never a granite piece). Returns how many panels were frosted.</summary>
        private static int FrostPanels(List<Shape> groups)
        {
            if (groups.Count == 0) return 0;
            Page page = null;
            try { page = groups[0].Page; } catch { }
            var sp = StonePage.Read(page);
            var done = new HashSet<int>();
            foreach (var g in groups)
            {
                PanelSpot panel = null;
                try { panel = sp.PanelOf(StonePage.Box(g), g); } catch { }
                if (panel == null || done.Contains(panel.Id) || ToolKit.IsLocked(panel.Shape) || LayerLocked(panel.Shape)) continue;
                try { panel.Shape.Fill.ApplyUniformFill(ToolKit.Shade(Frost)); done.Add(panel.Id); } catch { }
            }
            return done.Count;
        }

        private static void Finish(EngravingOutline.Result r, string title, double width, bool panelAsked, int panels, string how, int skipped)
        {
            Log.Write("lettering: " + title + " on " + (r?.Built ?? 0) + " objects, band " + ToolDialogs.Num(width) + " in, thin " + (r?.Thin ?? 0) + ", skipped " + (r?.Skipped ?? 0));
            if (r == null || r.Built == 0) throw new ToolStop("Nothing in the selection can take an outline. Select text or letters in curves that are not locked.");
            Select(r.Groups);
            var notes = new List<string>();
            if (how != null) notes.Add(how);
            if (r.Thin > 0) notes.Add("Check thin letters: " + ToolKit.Count(r.Thin, "letter or letter part", "letters or letter parts") + " had strokes thinner than twice the band (" +
                                      ToolDialogs.Num(width) + " in), so all of it became band. Use a narrower band (Ctrl+click) for them.");
            if (r.Skipped > 0) notes.Add(ToolKit.Count(r.Skipped, "object") + " left as they were: locked, or nothing to outline.");
            if (skipped > 0) notes.Add(SkippedNote(skipped));
            if (panelAsked && panels == 0) notes.Add("No panel was found around the lettering, so no panel was made steeled.");
            if (notes.Count > 0) ToolDialogs.Info(title, string.Join("\n\n", notes));
        }

        /// <summary>True for a group with the hidden original lettering of an outline letter or preset.</summary>
        internal static bool HasLetters(Shape s)
        {
            if (!ToolKit.IsGroup(s)) return false;
            try { foreach (Shape c in s.Shapes) if (EngravingTypes.PartOf(c) == "letters") return true; } catch { }
            return false;
        }

        internal static List<Shape> TopLevel(ShapeRange sel)
        {
            var list = new List<Shape>();
            foreach (Shape s in sel)
            {
                if (Proofs.ProofInfoBar.IsInfoBar(s) || ToolKit.GetTag(s, StonePage.LotTag) != null) continue;
                list.Add(s);
            }
            return list;
        }

        private const string OnlyStone = "Only granite pieces or panels are selected. Select the lettering itself.";

        /// <summary>
        /// The lettering in a selection for the presets: never the info bar or a lot number (left out quietly), never a
        /// granite piece, a panel or a picture (left out and counted in <paramref name="skipped"/>). A selected group
        /// that also holds a piece, a panel or other shapes is not painted whole: only its text, lettering curves (with
        /// a cut type) and outline letters are taken. A group of letters in curves only is taken whole.
        /// </summary>
        internal static List<Shape> Lettering(ShapeRange sel, out int skipped)
        {
            skipped = 0;
            var list = new List<Shape>();
            foreach (var s in TopLevel(sel))
            {
                if (NotLettering(s)) { skipped++; continue; }
                if (!ToolKit.IsGroup(s) || HasLetters(s)) { list.Add(s); continue; }
                bool hasText = false;
                try { hasText = ToolKit.Leaves(s).Any(ToolKit.IsText); } catch { }
                var keep = new List<Shape>();
                int left = 0;
                if (Collect(s, hasText, keep, ref left)) { list.Add(s); continue; }
                skipped += left;
                list.AddRange(keep);
            }
            return list;
        }

        /// <summary>Walks a group; true when every part of it is lettering (the group can then be taken whole).</summary>
        private static bool Collect(Shape s, bool textOnly, List<Shape> keep, ref int left)
        {
            if (Proofs.ProofInfoBar.IsInfoBar(s) || ToolKit.GetTag(s, StonePage.LotTag) != null || Tools.Pieces.IsJoint(s)) return false;
            if (NotLettering(s)) { left++; return false; }
            if (HasLetters(s)) { keep.Add(s); return true; }
            if (ToolKit.IsGroup(s))
            {
                var kids = new List<Shape>();
                try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
                var mine = new List<Shape>();
                bool all = true;
                foreach (var c in kids) all &= Collect(c, textOnly, mine, ref left);
                if (all && mine.Count > 0) { keep.Add(s); return true; }
                keep.AddRange(mine);
                return false;
            }
            if (!textOnly || ToolKit.IsText(s) || IsLetteringCut(EngravingTypes.Of(s))) { keep.Add(s); return true; }
            left++;
            return false;
        }

        private static bool IsLetteringCut(string cut) => cut != null && cut.IndexOf("panel", StringComparison.OrdinalIgnoreCase) < 0;

        /// <summary>A granite piece, a panel or a picture: the lettering presets never paint, tag or outline these.</summary>
        internal static bool NotLettering(Shape s)
        {
            try
            {
                if (s.Type == cdrShapeType.cdrBitmapShape) return true;
                if (ToolKit.GetTag(s, PanelsBuilder.Tag) != null) return true;
                if (ToolKit.GetTag(s, Tools.Pieces.PieceTag) == "1") return true;
                if (ToolKit.IsText(s)) return false;
                if (StonePage.IsPieceLike(s)) return true;
                return ShapesBuilder.Read(s) != null;          // a stone shape drawn by the shape builder

            }
            catch { return true; }
        }

        private static string SkippedNote(int n) =>
            ToolKit.Count(n, "shape") + " in the selection " + (n == 1 ? "is" : "are") + " not lettering (a granite piece, panel, picture or other shape) and " +
            (n == 1 ? "was" : "were") + " left as " + (n == 1 ? "it was." : "they were.");

        internal static bool LayerLocked(Shape s)
        {
            try { return LayerLocked(s.Layer); } catch { return false; }
        }

        internal static bool LayerLocked(Layer l)
        {
            try { return l != null && (!l.Editable || l.Master); } catch { return false; }
        }

        /// <summary>Paints every unlocked leaf gray with no outline. Returns how many leaves refused the fill (the first refusal is logged).</summary>
        private static int Paint(Shape s, int k)
        {
            int failed = 0;
            foreach (var leaf in ToolKit.Leaves(s))
            {
                if (ToolKit.IsLocked(leaf)) continue;
                try { if (leaf.CanHaveFill) leaf.Fill.ApplyUniformFill(ToolKit.Shade(k)); }
                catch (Exception ex)
                {
                    if (failed == 0) Log.Write("lettering: gray not applied: " + ex.Message);
                    failed++;
                }
                try { if (leaf.CanHaveOutline) leaf.Outline.SetNoOutline(); } catch { }
            }
            return failed;
        }

        internal static void Select(IEnumerable<Shape> shapes)
        {
            try
            {
                var range = ToolKit.App.CreateShapeRange();
                foreach (var s in shapes) { try { range.Add(s); } catch { } }
                if (range.Count > 0) range.CreateSelection();
            }
            catch { }
        }
    }
}
