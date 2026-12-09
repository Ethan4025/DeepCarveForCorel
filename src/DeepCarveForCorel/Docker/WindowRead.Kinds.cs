using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel
{
    // WindowRead, the view's data for each kind of selection: the page, a granite piece, text and lettering, a panel,
    // lines and shapes (the cheap first pass, the view and the slow second pass are in WindowRead.cs)
    internal static partial class WindowRead
    {
        // ------------------------------------------------------------------ nothing selected: the page

        private static object PageData(Document d)
        {
            var p = d.ActivePage;
            double w = p.SizeWidth, h = p.SizeHeight;
            var presets = WindowUnits.Presets(WindowSettings.PresetRows(ToolSettings.Text(WindowSettings.PresetsKey)));
            return new
            {
                page = new
                {
                    w = WindowUnits.Json(w), h = WindowUnits.Json(h),
                    orient = p.Orientation == cdrPageOrientation.cdrLandscape ? "landscape" : "portrait",
                    preset = WindowUnits.MatchPreset(presets, w, h)
                },
                // no "order" key here: the Order tab asks for it (win.order) only while it is open
            };
        }

        // ------------------------------------------------------------------ granite piece

        private static object PieceData(WindowSelection sel, WindowSize size)
        {
            var pieces = PieceShapes(sel, out int total);
            bool many = total > pieces.Count;   // past the read budget: the rest is not read, so nothing shows as shared
            var granites = new List<string>();
            var finishes = new List<string>();
            var roles = new List<string>();
            var thick = new List<double?>();
            foreach (var s in many ? new List<Shape>() : pieces)
            {
                GraniteTag tag = null;
                try { tag = FillsGranite.ReadTag(s); } catch { }
                granites.Add(tag?.Key);
                try { finishes.Add(FillsGranite.FinishOf(s, tag)?.ToString()); } catch { finishes.Add(null); }
                try { roles.Add(PieceRoles.Get(s)?.Name); } catch { roles.Add(null); }
                try { thick.Add(PieceRoles.ThicknessOf(s)); } catch { thick.Add(null); }
            }
            var t = many ? null : Same(thick, Near);
            return new
            {
                count = total,
                granite = many ? "mixed" : SameText(granites),
                finish = many ? "mixed" : SameText(finishes),
                role = many ? "mixed" : SameText(roles),
                thickness = WindowUnits.Json(t),
                wth = new[] { WindowUnits.Json(size?.w), WindowUnits.Json(t), WindowUnits.Json(size?.h) },
                snap = Pieces.On(Pieces.SnapKey),          // read only: the toolbar caption is left alone
            };
        }

        /// <summary>
        /// The pieces in the selection (the parts of a selected group of pieces too), at most <see cref="FactsBudget"/> of
        /// them: <paramref name="total"/> is how many there are in all.
        /// </summary>
        internal static List<Shape> PieceShapes(WindowSelection sel, out int total)
        {
            var list = new List<Shape>();
            total = 0;
            for (int i = 0; i < sel.Shapes.Count; i++)
            {
                var s = sel.Shapes[i];
                if (sel.Facts[i].Type == "group")
                {
                    try
                    {
                        var parts = s.Shapes;
                        total += parts.Count;
                        if (list.Count >= FactsBudget) continue;
                        foreach (Shape c in parts) { if (list.Count >= FactsBudget) break; list.Add(c); }
                    }
                    catch { }
                }
                else { total++; if (list.Count < FactsBudget) list.Add(s); }
            }
            return list;
        }

        // ------------------------------------------------------------------ text and lettering

        private static object TextData(WindowSelection sel)
        {
            var texts = new List<Shape>();
            foreach (var s in sel.Shapes) { try { texts.AddRange(ToolKit.Leaves(s).Where(ToolKit.IsText)); } catch { } }
            var all = sel.Shapes;
            var fonts = new List<string>();
            var styles = new List<cdrFontStyle?>();
            var sizes = new List<double?>();
            var charSp = new List<double?>();
            var lineSp = new List<double?>();
            var vshift = new List<double?>();
            var aligns = new List<string>();
            var widths = new List<double?>();
            var slants = new List<double?>();
            var caps = new List<double?>();
            double? kerning = null;
            var key = TextGeometry.KeyChar();
            // past the read budget the rest is not read: nothing shows as shared ("Mixed")
            bool many = texts.Count > FactsBudget;
            foreach (var t in many ? texts.Take(FactsBudget) : texts)
            {
                // each property into a local first, then all lists together: a text that fails to read adds null to
                // every list, so the lists stay in step
                string tFont = null, align = null;
                cdrFontStyle? tStyle = null;
                double? size = null, cs = null, ls = null, vs = null;
                try
                {
                    var story = t.Text.Story;
                    tFont = story.Font;
                    var st = story.Style;
                    tStyle = st == cdrFontStyle.cdrMixedFontStyle ? (cdrFontStyle?)null : st;
                    size = story.Size;
                    cs = story.CharSpacing;
                    ls = story.LineSpacing;
                    vs = story.VertShift;
                    align = Align(story.Alignment);
                }
                catch { tFont = null; tStyle = null; size = cs = ls = vs = null; align = null; }
                fonts.Add(tFont); styles.Add(tStyle); sizes.Add(size); charSp.Add(cs); lineSp.Add(ls); vshift.Add(vs); aligns.Add(align);
                try
                {
                    t.GetMatrix(out double d11, out double d12, out double d21, out double d22, out _, out _);
                    var ws = WindowUnits.WidthAndSlant(d11, d12, d21, d22);
                    widths.Add(ws.WidthPct); slants.Add(ws.Slant);
                }
                catch { widths.Add(null); slants.Add(null); }
                try { caps.Add(TextGeometry.EstimateCap(t, key)); } catch { caps.Add(null); }
            }
            // the Smallest size check (the patch) uses the same letter heights
            sel.CapsRead = !many;
            double? minCap = null;
            foreach (var c in caps) if (c != null && (minCap == null || c < minCap)) minCap = c;
            sel.MinCap = minCap;
            if (many)
            {
                fonts.Add(null); styles.Add(null); sizes.Add(null); charSp.Add(null); lineSp.Add(null); vshift.Add(null);
                aligns.Add(null); widths.Add(null); slants.Add(null); caps.Add(null);
            }
            // kerning: only when two letters of one text are picked with the text tool
            if (texts.Count == 1)
            {
                try
                {
                    var picked = texts[0].Text.Selection;
                    if (picked != null && picked.Length == 2) kerning = picked.RangeKerning;
                }
                catch { }
            }
            var font = SameText(fonts, null);
            var style = Same(styles);
            var names = font == null ? new List<string>() : WindowFonts.Styles(font);
            // different values come as null: the page shows "Mixed" (a "mixed" word would match no choice in the list)
            var cut = SameText(all.Select(s => { try { return EngravingTypes.Of(s); } catch { return null; } }), null);
            var paint = SameText(all.Select(s => { try { return EngravingTypes.PaintOf(s)?.Paint ?? FillsPaints.ShownPaint(s)?.Name ?? ""; } catch { return ""; } }), null);
            var role = SameText(all.Select(s => { try { var r = LetteringRoles.TaggedRole(s); return r == null ? null : WindowCounts.RoleOf(LetteringRoles.TagValue(r.Value)); } catch { return null; } }), null);
            bool? raisedOn = null;
            string stoneGranite = null;
            if (cut == EngravingTypes.RoundRaised || cut == EngravingTypes.SquareRaised) Raised(all, out raisedOn, out stoneGranite);
            return new
            {
                count = all.Count,
                texts = texts.Count,
                letters = sel.Facts.Sum(f => f.Letters),
                font,
                styles = names,
                style = style == null ? null : WindowUnits.NameIn(names, style.Value),
                letterSize = WindowUnits.Json(Same(caps, (a, b) => Math.Abs(a - b) < 0.005)),
                pointSize = WindowUnits.Json(Same(sizes, Near), 2),
                widthPct = WindowUnits.Json(Same(widths, (a, b) => Math.Abs(a - b) < 0.5), 1),
                slant = WindowUnits.Json(Same(slants, (a, b) => Math.Abs(a - b) < 0.05), 1),
                fontSet = ToolSettings.Text("lettering.font-set-last"),
                cut = EngravingTypes.Current(cut),
                raised = cut == EngravingTypes.RoundRaised || cut == EngravingTypes.SquareRaised,
                paint,
                charSpacing = WindowUnits.Json(Same(charSp, Near), 1),
                kerning,
                lineSpacing = WindowUnits.Json(Same(lineSp, Near), 1),
                baseline = WindowUnits.Json(Same(vshift, Near), 1),
                align = SameText(aligns, null),
                gaps = new
                {
                    across = WindowUnits.Json(ToolSettings.Number(PanelsSpacing.AcrossKey, 0)),
                    down = WindowUnits.Json(ToolSettings.Number(PanelsSpacing.DownKey, 0)),
                    acrossMode = PanelsSpacing.Mode(true),
                    downMode = PanelsSpacing.Mode(false),
                },
                role,
                raisedGranite = raisedOn,
                stoneGranite,
            };
        }

        /// <summary>
        /// Raised letters: whether they show a granite now (a granite tag on their parts) and the granite of the stone
        /// under them (the smallest granite stone under their middle), by name. Only read when the cut is raised.
        /// </summary>
        private static void Raised(List<Shape> all, out bool? on, out string stone)
        {
            on = null; stone = null;
            if (all.Count == 0) return;
            try
            {
                bool any = false, every = true, cut = false;
                int left = FactsBudget;   // tag reads in all (letters in curves can be thousands of parts)
                foreach (var s in all)
                {
                    bool has = false;
                    foreach (var leaf in ToolKit.Leaves(s))
                    {
                        if (--left < 0) { cut = true; break; }
                        try { if (FillsGranite.ReadTag(leaf)?.Key != null) { has = true; break; } } catch { }
                    }
                    if (cut) break;
                    any |= has; every &= has;
                }
                on = cut ? (bool?)null : every ? true : any ? (bool?)null : false;
                // the page's granite stones are read once and kept until a shape changes (WindowPageCache)
                stone = WindowPageCache.StoneUnder(all[0]);
            }
            catch (Exception ex) { Log.Write("window: raised letters not read: " + ex.Message); }
        }

        private static string Align(cdrAlignment a)
        {
            switch (a)
            {
                case cdrAlignment.cdrLeftAlignment: return "left";
                case cdrAlignment.cdrCenterAlignment: return "center";
                case cdrAlignment.cdrRightAlignment: return "right";
                case cdrAlignment.cdrFullJustifyAlignment: return "full";
                case cdrAlignment.cdrForceJustifyAlignment: return "force";
                case cdrAlignment.cdrNoAlignment: return "none";
                default: return null;
            }
        }

        // ------------------------------------------------------------------ panel

        private static object PanelData(WindowSelection sel)
        {
            var panel = PanelShape(sel);
            string kind = null;
            PanelUnit unit = null;
            if (panel != null)
            {
                try { unit = PanelsModel.UnitOf(panel, PanelsModel.UnitsNear(panel)); } catch { }
                try { kind = unit?.Kind ?? ToolKit.GetTag(panel, PanelUnit.KindTag); } catch { }
            }
            string finish = null;
            try { if (panel != null) finish = FillsGranite.FinishOf(panel, FillsGranite.ReadTag(panel))?.ToString(); } catch { }
            int rings = 0;
            try { rings = unit?.Rings.Count ?? 0; } catch { }
            return new
            {
                panelKind = PanelUnit.IsKind(kind) ? kind : null,
                margin = WindowPanelMargins.Read(kind),
                // round 6, 2026-12-09 (emblem plan 9.5 / 11.7): the SELECTED panel's own line values for the Rebuild block
                // (its build tag, or read from its pieces), not the shop's saved options; null when no panel is read
                lines = RebuildData(sel),
                finish,
                sections = rings + (panel != null ? 1 : 0),
                doubleOutline = rings > 0,
                finishLock = WindowMemory.PanelLock,
            };
        }

        /// <summary>
        /// The Rebuild block's values for the selected panel (round 6, 2026-12-09): { type (the style's words), hard, frost,
        /// bar, scallop, radius, filled, shape ("rect" | "rounded" | "scallop" | "curve"), corners ("square" | "scallop" |
        /// "drawn") }, or { blocked: "Uncompound first..." } when it can't be rebuilt here. Null when nothing is read.
        /// </summary>
        private static object RebuildData(WindowSelection sel)
        {
            try
            {
                var shapes = new List<Shape>();
                for (int i = 0; i < sel.Shapes.Count; i++) shapes.Add(sel.Shapes[i]);
                var own = PanelsRebuild.Find(shapes, out var problem);
                if (own == null) return problem == null || problem.StartsWith("Select", StringComparison.Ordinal) ? null : new { blocked = problem };
                var o = own.Options;
                return new
                {
                    type = WindowContract.PanelStyleLabel(o.Type),
                    hard = WindowUnits.Json(o.Hard),
                    frost = WindowUnits.Json(o.Frost),
                    bar = WindowUnits.Json(o.Bar),
                    scallop = o.Scallop,
                    radius = WindowUnits.Json(o.Radius),
                    filled = o.Filled,
                    shape = own.Shape,
                    corners = o.Scallop ? "scallop" : own.Shape == "rounded" || own.Shape == "curve" ? "drawn" : "square",
                };
            }
            catch (Exception ex) { Log.Write("window: panel lines not read: " + ex.Message); return null; }
        }

        /// <summary>The selected panel shape (the first one), or null.</summary>
        internal static Shape PanelShape(WindowSelection sel)
        {
            for (int i = 0; i < sel.Shapes.Count; i++)
            {
                if (!sel.Facts[i].Panel) continue;
                var s = sel.Shapes[i];
                // a sunk panel's shadow stands for its panel (review, round 6, 2026-12-09)
                bool shadow = false;
                try { shadow = PanelsBuilder.IsShadow(s); } catch { }
                if (!shadow) return s;
                Shape p = null;
                try { p = PanelsModel.PanelOfShadow(s); } catch { }
                if (p != null) return p;
            }
            return null;
        }

        // ------------------------------------------------------------------ lines and shapes

        private static object LinesData(WindowSelection sel)
        {
            var leaves = new List<Shape>();
            foreach (var s in sel.Shapes) { try { leaves.AddRange(LinesGeometry.Leaves(ToolKit.App.CreateShapeRange().Also(r => r.Add(s)))); } catch { leaves.Add(s); } }
            int curves = 0, nodes = 0;
            bool manyNodes = leaves.Count > WindowKinds.ManyAt;
            // past the read budget the rest is not read: the stroke shows as "Mixed"
            bool many = leaves.Count > FactsBudget;
            var widths = new List<double?>();
            var colors = new List<string>();
            if (many) { widths.Add(null); colors.Add(null); }
            foreach (var s in many ? leaves.Take(FactsBudget) : leaves)
            {
                try
                {
                    if (LinesGeometry.IsCurve(s)) { curves++; if (!manyNodes) nodes += s.Curve.Nodes.Count; }
                }
                catch { }
                try
                {
                    var o = s.Outline;
                    bool none = o.Type == cdrOutlineType.cdrNoOutline;
                    widths.Add(none ? 0 : o.Width);
                    colors.Add(none ? null : Hex(o.Color));
                }
                catch { widths.Add(null); colors.Add(null); }
            }
            // picked nodes: one curve, Shape tool
            int picked = 0;
            string nodeType = null;
            bool shapeTool = false;
            try { shapeTool = ToolKit.App.ActiveTool == cdrTools.cdrToolNodeEdit; } catch { }
            if (sel.Shapes.Count == 1 && LinesGeometry.IsCurve(sel.Shapes[0]))
            {
                try
                {
                    var nr = sel.Shapes[0].Curve.Selection();
                    picked = nr?.Count ?? 0;
                    if (picked > 0) nodeType = NodeWord(nr.Type);
                }
                catch { }
            }
            double max = ToolCatalog.Setting("lines.bolder")?.Max ?? 0.5;
            double? last = null;
            var lastText = ToolSettings.Text(LinesTools.ContourLastKey);
            if (lastText != null) last = ToolSettings.Number(LinesTools.ContourLastKey, double.NaN);
            return new
            {
                curves,
                shapes = leaves.Count,
                nodes = manyNodes ? (object)"many" : nodes,
                stroke = new { width = WindowUnits.Json(Same(widths, Near)), color = SameText(colors, null) },
                contour = new
                {
                    size = WindowUnits.Json(WindowContour.StartSize(last, ToolSettings.Number("lines.bolder", 0.015), max)),
                    max,
                    holes = ToolSettings.Flag(LinesTools.ContourHolesKey, true),
                    corner = WindowContour.Corner(ToolSettings.Text(LinesTools.ContourCornerKey)).ToLowerInvariant(),
                    keep = ToolSettings.Flag(WindowContour.KeepKey, false),
                },
                nodePick = new { count = picked, type = nodeType, shapeTool },
                grouped = WindowKinds.UngroupFirst(sel.Facts),
                tolerance = WindowUnits.Json(ToolSettings.Number("lines.reduce", 0.003)),
            };
        }

        internal static string NodeWord(cdrNodeType t)
        {
            switch (t)
            {
                case cdrNodeType.cdrCuspNode: return "cusp";
                case cdrNodeType.cdrSmoothNode: return "smooth";
                case cdrNodeType.cdrSymmetricalNode: return "symmetric";
                default: return null;
            }
        }

        /// <summary>A color as "#rrggbb" (a copy is turned to RGB; the shape's own color is not changed).</summary>
        internal static string Hex(Color c)
        {
            try
            {
                if (c == null) return null;
                var copy = new Color();
                copy.CopyAssign(c);
                copy.ConvertToRGB();
                return "#" + copy.RGBRed.ToString("x2") + copy.RGBGreen.ToString("x2") + copy.RGBBlue.ToString("x2");
            }
            catch { return null; }
        }
    }
}
