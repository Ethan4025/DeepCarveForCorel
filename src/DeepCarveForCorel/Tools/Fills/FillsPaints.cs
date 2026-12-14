using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One paint or leaf for lettering and carvings.</summary>
    internal sealed class PaintColor
    {
        /// <summary>The paint's name, e.g. "Blue", "SF 80 Gold", "Gold leaf".</summary>
        public string Name;
        /// <summary>"Lithichrome", "Metallic", "Leaf" or "Plain" (Black and White, 2026-12-09) (how the list groups them).</summary>
        public string Kind;
        /// <summary>The engraving type the paint is listed as: Lithichrome paint, Gold leaf, Silver leaf or Copper leaf.</summary>
        public string Type;
        /// <summary>The color (#RRGGBB). For leaf: the middle color (the palette's flat swatch).</summary>
        public string Hex;
        /// <summary>Leaf only: the gradient's stops, "#RRGGBB@position" (0..100), first and last at 0 and 100.</summary>
        public string[] Stops;

        public bool IsLeaf => Stops != null;
        public string Label => Kind == "Leaf" ? Name : Name + " (" + (Kind == "Metallic" ? "metallic paint" : Kind == "Plain" ? "paint" : "Lithichrome") + ")";
        /// <summary>Black or White (owner Q9-1, 2026-12-08): paint only through its tag, never read from a color alone.</summary>
        public bool IsPlain => Kind == "Plain";
    }

    /// <summary>
    /// Lithichrome paint colors (the owner's exact values, 2026-12-03), the metallic paints, and gold, silver and copper
    /// leaf as metallic linear gradients (several stops, so they read as leaf on screen and in a PDF proof). The Paint tool
    /// puts one on the selected lettering or carving and keeps it on the shape (tag DeepCarvePaint, see
    /// <see cref="EngravingTypes.PaintTag"/>), so the proof info bar lists "Lithichrome paint" / "Gold leaf" with the cut types.
    /// </summary>
    internal static class FillsPaints
    {
        internal const string LastKey = "fills.paint-last";
        internal const string PaletteName = "DeepCarve paints";

        /// <summary>The paints and leaf: the design library's list from deepcarve.design when one is kept
        /// (<see cref="DesignLibrarySync"/>: DeepCarve's stock plus the shop's own, without the ones it hid), else <see cref="BuiltIn"/>.</summary>
        public static PaintColor[] All => DesignLibrarySync.Paints() ?? BuiltIn;

        /// <summary>The built-in list (the same as the design library's stock paints and leaf).</summary>
        public static readonly PaintColor[] BuiltIn =
        {
            L("Violet", "#5E2E6A"), L("Purple", "#190740"), L("Blue", "#113870"), L("Light Blue", "#1386C5"),
            L("Dark Green", "#054C3E"), L("#5 Green", "#196743"), L("Leaf Green", "#467741"), L("Light Green", "#70C6A2"),
            L("Light Yellow", "#F9E91B"), L("Golden Yellow", "#EAC31F"), L("Auburn Orange", "#D2721C"),
            L("Tan", "#A26928"), L("Light Brown", "#B68336"), L("Warm Brown", "#854F1B"), L("Maroon", "#5E2130"),
            L("Dark Brown", "#352624"), L("Rust Red", "#7A371E"), L("Red", "#E63232"), L("Pink", "#CE7A90"),
            L("Flesh", "#F6D3D1"), L("Gray", "#262628"),
            M("Silver", "#778184"), M("Gold", "#82743D"), M("SF 80 Gold", "#897638"), M("Bronze", "#5D4732"),
            new PaintColor { Name = "Gold leaf", Kind = "Leaf", Type = EngravingTypes.GoldLeaf, Hex = "#D4AF37",
                Stops = new[] { "#8A6A1F@0", "#E9C766@18", "#B8902F@36", "#F7E7A6@52", "#A57C25@70", "#E2BE5C@86", "#9C7726@100" } },
            new PaintColor { Name = "Silver leaf", Kind = "Leaf", Type = EngravingTypes.SilverLeaf, Hex = "#C0C3C7",
                Stops = new[] { "#8B9096@0", "#E4E7EA@18", "#A3A8AE@36", "#F8F9FA@52", "#8E9399@70", "#D6D9DC@86", "#91969C@100" } },
            new PaintColor { Name = "Copper leaf", Kind = "Leaf", Type = EngravingTypes.CopperLeaf, Hex = "#B87333",
                Stops = new[] { "#7A3E1D@0", "#D98A5A@18", "#A35A30@36", "#F2B993@52", "#8C4A24@70", "#CF8050@86", "#7F4220@100" } },
            // owner Q9-1, 2026-12-08: Black and White in the main Paint tool too. Kind "Plain", at the END of the list so no
            // other paint changes position; ExactColor never reads them (plain black lettering is not paint; plan 9.2)
            P("Black", "#000000"), P("White", "#FFFFFF"),
        };

        private static PaintColor L(string name, string hex) => new PaintColor { Name = name, Kind = "Lithichrome", Type = EngravingTypes.LithichromePaint, Hex = hex };
        private static PaintColor M(string name, string hex) => new PaintColor { Name = name, Kind = "Metallic", Type = EngravingTypes.LithichromePaint, Hex = hex };
        private static PaintColor P(string name, string hex) => new PaintColor { Name = name, Kind = "Plain", Type = EngravingTypes.LithichromePaint, Hex = hex };

        public static PaintColor Find(string name) => All.FirstOrDefault(p => p.Name.Equals((name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

        // ------------------------------------------------------------ colors

        /// <summary>Red, green, blue (0..255) of "#RRGGBB".</summary>
        internal static int[] Bytes(string hex)
        {
            var h = (hex ?? "#000000").TrimStart('#');
            int v = int.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new[] { (v >> 16) & 255, (v >> 8) & 255, v & 255 };
        }

        internal static Color Rgb(string hex)
        {
            var b = Bytes(hex);
            var c = new Color();
            c.RGBAssign(b[0], b[1], b[2]);
            return c;
        }

        /// <summary>Gives one shape (no group) the paint: a flat RGB color, or for leaf a 45° metallic gradient.</summary>
        internal static void Put(Shape s, PaintColor p)
        {
            if (!p.IsLeaf) { s.Fill.ApplyUniformFill(Rgb(p.Hex)); return; }
            var stops = p.Stops.Select(Stop).ToList();
            var f = s.Fill.ApplyFountainFill(Rgb(stops[0].Hex), Rgb(stops[stops.Count - 1].Hex), cdrFountainFillType.cdrLinearFountainFill,
                                             45, 0, 0, 50, cdrFountainFillBlendType.cdrDirectFountainFillBlend, 0, 0);
            if (f == null) { try { f = s.Fill.Fountain; } catch { } }
            if (f == null) return;
            for (int i = 1; i < stops.Count - 1; i++)
            {
                try { f.Colors.Add(Rgb(stops[i].Hex), stops[i].Pos); }
                catch (Exception ex) { Log.Write("tools: leaf gradient stop not added: " + ex.Message); }
            }
        }

        /// <summary>
        /// True while a paint-marked shape (tag DeepCarvePaint or a paint engraving type) still shows paint: any part (or
        /// letter run of a text) with a color that is not a plain gray, or a gradient. False when every part shows a shop
        /// gray, a granite picture or no fill: the mark is left over from an undone Paint (tags are not covered by
        /// CorelDRAW's undo), and the fill wins. Also false when the mark names a paint and every painted part shows the
        /// exact color of another paint (Gold leaf painted Blue, then Ctrl+Z: the mark says Blue, the letters show Gold
        /// leaf). True when the fill can't be read (left alone, as before).
        /// </summary>
        internal static bool StillPainted(Shape s)
        {
            try
            {
                PaintColor named = null;
                try { named = Find(EngravingTypes.PaintOf(s)?.Paint); } catch { }
                int read = 0;
                bool other = false;
                bool Shows(Fill fill)
                {
                    read++;
                    // Black and White (round 5, 2026-12-09) are plain grays: painted while the fill is that exact color
                    if (named != null && named.IsPlain) return ShowsPlain(fill, named);
                    if (!Colored(fill)) return false;
                    if (named == null) return true;
                    var shown = ExactColor(fill);
                    if (shown == null || shown == named) return true;   // the named paint, or a color tweaked by hand
                    other = true;
                    return false;
                }
                foreach (var part in FillsGranite.Parts(new[] { s }))
                {
                    bool can = false;
                    try { can = part.CanHaveFill; } catch { }
                    if (!can) continue;
                    var runs = FillsGranite.MixedRuns(part);
                    if (runs != null)
                    {
                        foreach (var r in runs) if (Shows(r.Fill)) return true;
                    }
                    else if (Shows(part.Fill)) return true;
                }
                return read == 0 && !other;
            }
            catch { return true; }
        }

        /// <summary>
        /// The paint or leaf a shape shows (on itself or through a group around it): the paint its mark names while the
        /// shape still shows that paint, else the paint whose exact color it shows; null when it is not painted or shows
        /// a color that is no paint of the list.
        /// </summary>
        public static PaintColor ShownPaint(Shape s)
        {
            var owner = PaintOwner(s);
            if (owner == null) return null;
            PaintColor named = null;
            try { if (Marked(owner) && StillPainted(owner)) named = Find(EngravingTypes.PaintOf(owner)?.Paint); } catch { }
            return named ?? ExactColorIn(s);
        }

        // a Black or White paint still shown: a flat fill in its exact color (RGB, or CMYK black / white)
        private static bool ShowsPlain(Fill fill, PaintColor p)
        {
            try
            {
                if (fill.Type != cdrFillType.cdrUniformFill) return false;
                var c = fill.UniformColor;
                var v = RgbOf(c);
                if (v != null) return v.Value == RgbOf(p.Hex);
                int k = FillsGranite.FillK(fill);
                return p.Name == "Black" ? k == 100 : k == 0;
            }
            catch { return false; }
        }

        // a fill that is paint-like: a color that is not a plain gray, or any gradient, texture, hatch or PostScript fill
        private static bool Colored(Fill fill)
        {
            try
            {
                switch (fill.Type)
                {
                    case cdrFillType.cdrNoFill:
                    case cdrFillType.cdrPatternFill: return false;
                    case cdrFillType.cdrUniformFill: return FillsGranite.FillK(fill) < 0;
                    default: return true;
                }
            }
            catch { return true; }
        }

        // ------------------------------------------------------------ is this painted? (one shared detector)

        /// <summary>
        /// True when the shape is painted (paint or leaf), on itself or through a group around it: see <see cref="PaintOwner"/>.
        /// The one "is this painted" check for the granite, finish, swap and proof code.
        /// </summary>
        public static bool IsPainted(Shape s) => PaintOwner(s) != null;

        /// <summary>
        /// The painted shape or group a shape belongs to (itself, or the group that carries the paint), or null. Painted =
        /// a paint mark (the Paint tool's tag DeepCarvePaint, or a paint or leaf engraving type) on the shape or a group
        /// around it that still shows paint (<see cref="StillPainted"/>: a mark left over after Ctrl+Z does not count),
        /// or a fill in one of the exact paint colors (a flat Lithichrome or metallic color, or a gold, silver or copper
        /// leaf gradient), so paint put on by hand from the palette counts too. A text whose letters are partly in a shop
        /// finish gray (a gray name with a gold cross) is not painted as a whole.
        /// </summary>
        public static Shape PaintOwner(Shape s)
        {
            if (s == null) return null;
            try
            {
                var p = s;
                for (int depth = 0; p != null && depth < 10; depth++)
                {
                    if (Marked(p) && StillPainted(p)) return p;
                    Shape up = null;
                    try { up = p.ParentGroup; } catch { }
                    p = up;
                }
                if (ExactColor(s) != null && !HasFinishLetters(s)) return s;
            }
            catch { }
            return null;
        }

        /// <summary>True when the shape itself carries a paint mark (tag DeepCarvePaint or a paint or leaf engraving type), shown or not.</summary>
        public static bool Marked(Shape s)
        {
            try { if (EngravingTypes.PaintOf(s) != null) return true; } catch { }
            try
            {
                var t = EngravingTypes.Of(s);
                if (t != null && EngravingTypes.PaintTypes.Any(x => x.Equals(t.Trim(), StringComparison.OrdinalIgnoreCase))) return true;
            }
            catch { }
            return false;
        }

        /// <summary>The paint whose exact color the shape's fill shows (a flat paint color, or a leaf gradient by its end colors), or null.</summary>
        public static PaintColor ExactColor(Shape s)
        {
            try { return ExactColor(s.Fill); } catch { return null; }
        }

        /// <summary>The paint whose exact color the first part of a shape or group (or run of a text's letters) shows, or null.</summary>
        public static PaintColor ExactColorIn(Shape s)
        {
            try
            {
                foreach (var part in FillsGranite.Parts(new[] { s }))
                {
                    var runs = FillsGranite.MixedRuns(part);
                    if (runs != null) { foreach (var r in runs) { var c = ExactColor(r.Fill); if (c != null) return c; } }
                    else { var c = ExactColor(part); if (c != null) return c; }
                }
            }
            catch { }
            return null;
        }

        /// <summary>As <see cref="ExactColor(Shape)"/>, for one fill (a shape's, or one run of a text's letters).</summary>
        public static PaintColor ExactColor(Fill fill)
        {
            try
            {
                var ft = fill.Type;
                if (ft == cdrFillType.cdrUniformFill)
                {
                    var v = RgbOf(fill.UniformColor);
                    // owner Q9-1 / emblem plan 9.2 (2026-12-09): Black and White are never read from a color alone, so plain
                    // black (K100) or white (K0) lettering does not count as painted; only their paint tag says so
                    return v == null ? null : All.FirstOrDefault(p => !p.IsPlain && RgbOf(p.Hex) == v.Value);
                }
                if (ft == cdrFillType.cdrFountainFill)
                {
                    var f = fill.Fountain;
                    var a = RgbOf(f.StartColor);
                    var b = RgbOf(f.EndColor);
                    return All.FirstOrDefault(p => p.IsLeaf && (RgbOf(StopHex(p.Stops[0])) == a || RgbOf(StopHex(p.Stops[p.Stops.Length - 1])) == b));
                }
            }
            catch { }
            return null;
        }

        // a text with letters in a shop finish gray (a gray name with a gold cross): its colored letters are not the whole text
        private static bool HasFinishLetters(Shape s)
        {
            var runs = FillsGranite.MixedRuns(s);
            if (runs == null) return false;
            foreach (var r in runs)
            {
                try { if (FillsFinish.FromK(FillsGranite.FillK(r.Fill)) != null) return true; } catch { }
            }
            return false;
        }

        private static int? RgbOf(Color c)
        {
            try
            {
                if (c == null || c.Type != cdrColorType.cdrColorRGB) return null;
                return (c.RGBRed << 16) | (c.RGBGreen << 8) | c.RGBBlue;
            }
            catch { return null; }
        }

        private static int RgbOf(string hex)
        {
            var b = Bytes(hex);
            return (b[0] << 16) | (b[1] << 8) | b[2];
        }

        private static string StopHex(string stop) => stop.Split('@')[0];

        /// <summary>A CSS look for the docker's swatch: the flat color, or the leaf's 45° gradient.</summary>
        internal static string Css(PaintColor p)
        {
            if (!p.IsLeaf) return p.Hex;
            return "linear-gradient(135deg, " + string.Join(", ", p.Stops.Select(x => { var st = Stop(x); return st.Hex + " " + st.Pos + "%"; })) + ")";
        }

        private static (string Hex, int Pos) Stop(string text)
        {
            var at = text.IndexOf('@');
            return (text.Substring(0, at), int.Parse(text.Substring(at + 1), CultureInfo.InvariantCulture));
        }

        // ------------------------------------------------------------ the Paint tool

        /// <summary>
        /// "Paint or gold leaf…": asks which paint, then paints the selected lettering and carvings (see <see cref="PaintSelection"/>).
        /// "No paint" takes it off again: the object gets its engraving type's gray, or the gray it had before (a finish shade
        /// comes back as that finish's shade in use, blue or gray: the paint mark keeps the finish key, not the exact color).
        /// </summary>
        internal static void Run(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the lettering or carving to paint first.");
            var top = FillsSpecial.TopLevel(sel);
            if (top.Count == 0) throw new ToolStop("Select the lettering or carving to paint first (the proof info bar can't be painted).");

            var labels = new List<string> { "No paint (take the paint off)" };
            labels.AddRange(All.Select(p => p.Label));
            string current = null;
            foreach (var s in top) { var m = EngravingTypes.PaintOf(s); if (m != null && StillPainted(s)) { current = m.Paint; break; } }
            var last = current ?? ToolSettings.Text(LastKey, "Gold leaf");
            int pick = Math.Max(0, Array.FindIndex(All, p => p.Name.Equals(last, StringComparison.OrdinalIgnoreCase)) + 1);
            var r = ToolDialogs.Form("Paint or gold leaf", "Which paint or leaf goes on the selection?",
                new FormField
                {
                    Key = "paint", Label = "Paint", Kind = "choice", Options = labels.ToArray(), Value = pick,
                    Help = "Listed on the proof as Lithichrome paint, Gold leaf, Silver leaf or Copper leaf, next to the cut type."
                });
            if (r == null) return;
            int chosen = (int)r["paint"];
            if (chosen < 0 || chosen > All.Length) return;
            if (chosen == 0) { RemoveFromSelection(); return; }
            var line = PaintSelection(All[chosen - 1], out bool problems);
            if (problems) ToolDialogs.Info("Paint or gold leaf", line);
        }

        /// <summary>
        /// Paints the selected lettering and carvings with one paint color (every unlocked part of a group; an outline
        /// letter's hidden words are left alone) as one undo step, and keeps the paint on each object (tag DeepCarvePaint),
        /// so the proof lists it. Text stays text. Granite pieces (die, base...) and shapes showing granite keep their
        /// granite; lettering that only remembers a granite in its plain gray (K100 lettering, K0 white) can be painted.
        /// Used by the Paint tool, the Finishes & colors tab's Paint colors and the Paint drop-down's leaf entries.
        /// <paramref name="problems"/>: something was left alone (the line should be shown).
        /// </summary>
        internal static string PaintSelection(PaintColor paint, out bool problems)
        {
            problems = false;
            var sel = ToolKit.Selection(1, "Select the lettering or carving to paint first.");
            var top = FillsSpecial.TopLevel(sel);
            if (top.Count == 0) throw new ToolStop("Select the lettering or carving to paint first (the proof info bar can't be painted).");
            ToolSettings.SetText(LastKey, paint.Name);

            // granite pieces (die, base...) keep their granite: only the lettering and carving on them is painted
            var pieces = new HashSet<int>(FillsPerPiece.PieceIds(ToolKit.Doc, ToolKit.Doc.ActivePage));
            int done = 0, locked = 0, skippedPieces = 0;
            var regrouped = new Dictionary<int, Shape>();
            ToolKit.Run("Paint: " + paint.Name, d =>
            {
                foreach (var s in top)
                {
                    if (!FillsSpecial.Editable(s)) { locked++; continue; }
                    // emblem plan 9.4 / 11.6 (round 5, 2026-12-09): an emblem, built panel or compounded piece takes the paint
                    // on its LINES (the whole emblem, owner 2026-12-08), never a fill; its granite inside is left alone
                    if (Emblems.IsEmblem(s) || Emblems.IsSet(s))
                    {
                        if (EmblemColours.Paint(s, paint, out var newTop) > 0) done++;
                        // review, 2026-12-09: leaf paint groups a single-shape emblem with its overlays (selected again below)
                        try { if (newTop != null && newTop.StaticID != s.StaticID) regrouped[s.StaticID] = newTop; } catch { }
                        continue;
                    }
                    int id = 0;
                    try { id = s.StaticID; } catch { }
                    if (pieces.Contains(id) || ShowsGranite(s)) { skippedPieces++; continue; }
                    // an old mark left over after Ctrl+Z (the shape shows its gray again): the gray shown now is the one to go back to
                    var before = EngravingTypes.PaintOf(s);
                    bool stale = before != null && !StillPainted(s);
                    int was = -1, painted = 0;
                    bool graniteInside = false;
                    foreach (var leaf in Leaves(s))
                    {
                        if (!FillsSpecial.CanFill(leaf)) continue;
                        // a granite shape grouped with the lettering (a small frosted panel...) keeps its granite
                        if (ShowsGranite(leaf) || FillsGranite.Shows(leaf, out _, out _)) { graniteInside = true; continue; }
                        if (was < 0) was = ToolKit.GrayK(leaf);
                        try { Put(leaf, paint); painted++; }
                        catch (Exception ex) { Log.Write("tools: paint skipped a part: " + ex.Message); }
                    }
                    if (graniteInside) skippedPieces++;
                    if (painted == 0) continue;
                    // the paint shown now wins over a paint (or old stain) the granite tag remembered for "Bring back granite"
                    FillsGranite.ForgetPaint(s);
                    int keep = before != null && before.Was >= 0 && (!stale || was < 0) ? before.Was : was;
                    EngravingTypes.SetPaint(s, new PaintMark { Paint = paint.Name, Type = paint.Type, Was = keep });
                    EngravingByColor.Apply(new[] { s });          // the shop's color table: the cut type of this paint color
                    done++;
                }
            });
            if (regrouped.Count > 0)
            {
                try
                {
                    var again = top.Select(x => { try { return regrouped.TryGetValue(x.StaticID, out var g) ? g : x; } catch { return x; } })
                                   .Where(LinesGeometry.Alive).ToList();
                    LinesGeometry.Range(again).CreateSelection();
                }
                catch { }
            }
            Log.Write("tools: paint " + paint.Name + " on " + done + " objects, " + locked + " locked, " + skippedPieces + " granite left alone");
            var notes = new List<string>();
            if (skippedPieces > 0) notes.Add(FillsActions.Shapes(skippedPieces) + " left alone: granite pieces (die, base...) and granite shapes keep their granite. Select the lettering only.");
            if (locked > 0) notes.Add(FillsActions.Shapes(locked) + " locked, left as they were.");
            if (done == 0) throw new ToolStop(notes.Count > 0 ? string.Join("\n", notes) : "Nothing in the selection can take a paint.");
            problems = notes.Count > 0;
            return paint.Name + " on " + FillsActions.Shapes(done) + "." + (notes.Count > 0 ? "\n" + string.Join("\n", notes) : "");
        }

        // true when the shape sits inside a compounded piece's hidden originals below <paramref name="top"/> (left alone)
        private static bool InOriginals(Shape s, Shape top)
        {
            try
            {
                for (var p = s; p != null && p.StaticID != top.StaticID; p = p.ParentGroup)
                    if (Emblems.IsOriginal(p)) return true;
            }
            catch { }
            return false;
        }

        // a shape that shows (or remembers) a granite picture; lettering remembering a granite in its plain gray (K100, K0) does not count
        private static bool ShowsGranite(Shape s)
        {
            try
            {
                var tag = FillsGranite.ReadTag(s);
                if (!FillsGranite.IsGranite(tag)) return false;
                return !(tag.FinishValue is GraniteFinish f && FillsFinish.IsPlain(f));
            }
            catch { return false; }
        }

        /// <summary>
        /// Takes the paint off the selected objects as one undo step: each gets its engraving type's gray, or the gray it had
        /// before it was painted (K100 lettering when that is not known; a finish shade as that finish's shade in use, see
        /// FinishShades). Marks left over after Ctrl+Z are cleared too.
        /// </summary>
        internal static string RemoveFromSelection()
        {
            var sel = ToolKit.Selection(1, "Select the painted lettering or carving first.");
            var top = FillsSpecial.TopLevel(sel);
            int done = 0, kept = 0;
            ToolKit.Run("Take the paint off", d =>
            {
                foreach (var s in top)
                {
                    if (!FillsSpecial.Editable(s)) continue;
                    // an emblem's line paint (round 5, 2026-12-09): the lines get their old colour back
                    // review, 2026-12-09: then the old fill paint below is still taken off it too (an older drawing, or a
                    // Monu-Cad emblem marked on import, can carry fill paint on its curves or on the group); a compounded
                    // piece's hidden originals keep their own paint (owner Q10-1)
                    bool emblem = Emblems.IsEmblem(s) || Emblems.IsSet(s);
                    bool emblemDone = emblem && EmblemColours.Paint(s, null) > 0;
                    if (emblemDone) done++;
                    bool hadMark = false;
                    foreach (var hit in EngravingTypes.PaintTagged(s, true).ToList())
                    {
                        if (emblem && InOriginals(hit.Key, s)) continue;
                        hadMark = true;
                        if (emblemDone) done--;   // counted once per emblem
                        emblemDone = false;
                        var m = EngravingTypes.PaintOf(hit.Key);
                        var type = EngravingTypes.Of(hit.Key);
                        if (!(type != null && EngravingTypes.ApplyLook(hit.Key, type)))
                        {
                            int k = m != null && m.Was >= 0 ? m.Was : FillsFinish.K(GraniteFinish.Lettering);
                            bool refused = false;
                            foreach (var leaf in Leaves(hit.Key))
                                if (FillsSpecial.CanFill(leaf))
                                {
                                    try { leaf.Fill.ApplyUniformFill(ToolKit.Shade(k)); }
                                    catch (Exception ex)
                                    {
                                        if (kept == 0 && !refused) Log.Write("fills: paint not taken off: " + ex.Message);
                                        refused = true;
                                    }
                                }
                            if (refused) kept++;
                        }
                        EngravingTypes.SetPaint(hit.Key, null);
                        done++;
                    }
                    // the paint must not come back with the granite either (a grayed drawing remembers it in the granite tag)
                    if (FillsGranite.ForgetPaint(s) && !hadMark && !emblemDone) done++;
                }
            });
            if (done == 0) throw new ToolStop("Nothing in the selection is painted.");
            var note = "Paint taken off " + FillsActions.Shapes(done) + ".";
            if (kept > 0) note += " " + FillsActions.Shapes(kept) + " kept " + (kept == 1 ? "its" : "their") + " color: CorelDRAW would not change " + (kept == 1 ? "it." : "them.");
            return note;
        }

        /// <summary>
        /// Paints one shape (old drawings: the paint color an old stain color becomes, see <see cref="FillsOldStains"/>) and
        /// marks it, remembering <paramref name="was"/> (its plain gray) for No paint.
        /// </summary>
        internal static void PutMarked(Shape s, PaintColor p, int was)
        {
            var before = EngravingTypes.PaintOf(s);
            Put(s, p);
            EngravingTypes.SetPaint(s, new PaintMark { Paint = p.Name, Type = p.Type, Was = before != null && before.Was >= 0 ? before.Was : was });
        }

        /// <summary>
        /// Puts a paint back on one part (granite brought back on grayed lettering): marked on the part itself, unless the
        /// part or a group around it already carries the paint mark (the Paint tool marks the whole lettering group).
        /// </summary>
        internal static void PutKept(Shape s, PaintColor p, int was)
        {
            Shape up = null;
            try { up = s.ParentGroup; } catch { }
            for (int depth = 0; up != null && depth < 10; depth++)
            {
                if (Marked(up)) { Put(s, p); return; }
                Shape next = null;
                try { next = up.ParentGroup; } catch { }
                up = next;
            }
            PutMarked(s, p, was);
        }


        // every unlocked part, except an outline letter's hidden original words
        private static IEnumerable<Shape> Leaves(Shape s)
        {
            foreach (var leaf in ToolKit.Leaves(s))
            {
                if (ToolKit.IsLocked(leaf)) continue;
                if (EngravingTypes.PartOf(leaf) == "letters") continue;
                if (FillsSpecial.IsBitmap(leaf)) continue;
                yield return leaf;
            }
        }

        // ------------------------------------------------------------ palette file

        /// <summary>
        /// Writes the paints as a CorelDRAW color palette (XML) to Documents\DeepCarve\Palettes\DeepCarve paints.xml and
        /// returns its path. Leaf is a flat middle color there (a palette can't hold a gradient).
        /// </summary>
        internal static string SavePalette()
        {
            var folder = ToolPaths.Own("Palettes");
            var path = Path.Combine(folder, PaletteName + ".xml");
            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.AppendLine("<palette guid=\"{5F1D2C7A-3B4E-4C1D-9E7A-0D3C2B1A6E55}\" name=\"" + PaletteName + "\">");
            sb.AppendLine("  <colors>");
            sb.AppendLine("    <page>");
            foreach (var p in All)
            {
                var c = Bytes(p.Hex);
                string t(int v) => (v / 255.0).ToString("0.######", CultureInfo.InvariantCulture);
                var name = p.Kind == "Lithichrome" || p.IsPlain ? p.Name : p.Kind == "Metallic" ? p.Name + " (metallic)" : p.Name + " (flat)";
                sb.AppendLine("      <color cs=\"RGB\" tints=\"" + t(c[0]) + "," + t(c[1]) + "," + t(c[2]) + "\" name=\"" +
                              System.Security.SecurityElement.Escape(name) + "\"/>");
            }
            sb.AppendLine("    </page>");
            sb.AppendLine("  </colors>");
            sb.AppendLine("</palette>");
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            Log.Write("tools: paint palette saved");
            return path;
        }
    }
}
