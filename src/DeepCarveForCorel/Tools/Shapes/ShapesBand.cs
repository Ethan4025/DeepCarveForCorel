using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The band builder. The designer draws one small section inside a section box ("Band section box"); "Build band"
    /// repeats it into a full band on a piece: one-way (from one end to the other) or centered (from the middle, both
    /// ways, the left half mirrored if wanted). The section box and its drawing stay where they are, so the band can be
    /// built again: building again replaces the band made from the same box ("DeepCarveBand" tag on the band,
    /// "DeepCarveBandBox" on the box).
    ///
    /// Owner, 2026-12-08: "it is not going all the way across or along the top curve; we can also add a drop down option
    /// of middle, bottom, left, right, and top and a check box for contour; then if we have odd sides we can follow the
    /// odd contour of the odd sides if they are not straight, and if we do not check contour then we will make it straight
    /// no matter what the sides are." (His photos: a leaf band under a serp top, a polished band down the left of a die,
    /// bands along the top of a die and along bases.) So:
    ///   - Position: Top, Middle, Bottom, Left or Right; Offset is measured from that edge (Middle: from the centre, + up).
    ///   - Contour on: the band follows that side of the outline (a serp or French curve top right down to its shoulders,
    ///     tapered, convex or concave sides), each section bent along it. Off: always straight, across the whole piece.
    ///   - The band always runs past both ends and is PowerClipped into a copy of the piece's outline (no outline, no
    ///     fill), so it reaches edge to edge and stays editable (Edit PowerClip).
    ///   - A Shape Builder piece (a group) is fine: its largest closed outline is the piece.
    /// Bands built before keep rebuilding: their "follow" is Contour, their "inset" is Offset, and they sit at the Top.
    /// </summary>
    internal static class ShapesBand
    {
        public const string BoxTag = "DeepCarveBandBox";
        public const string BandTag = "DeepCarveBand";
        internal const string GapKey = "shapes.band-gap";
        internal const string CenteredKey = "shapes.band-centered";
        internal const string MirrorKey = "shapes.band-mirror";
        internal const string BoxWidthKey = "shapes.band-box-width";
        internal const string BoxHeightKey = "shapes.band-box-height";
        // owner, 2026-12-08: these four replace "Follow the top shape" and "Inset"
        internal const string PositionKey = "shapes.band-position";
        internal const string ContourKey = "shapes.band-contour";
        internal const string WidthKey = "shapes.band-width";
        internal const string OffsetKey = "shapes.band-offset";

        internal static readonly string[] Positions = { "Top", "Middle", "Bottom", "Left", "Right" };

        internal sealed class Options
        {
            [JsonProperty("box")] public int Box;
            [JsonProperty("piece")] public int Piece;
            [JsonProperty("centered")] public bool Centered = true;
            [JsonProperty("mirror")] public bool Mirror;
            [JsonProperty("gap")] public double Gap;
            // owner, 2026-12-08
            [JsonProperty("position", NullValueHandling = NullValueHandling.Ignore)] public string Position;
            [JsonProperty("contour", NullValueHandling = NullValueHandling.Ignore)] public bool? Contour;
            /// <summary>Across the band; null: the section box's height.</summary>
            [JsonProperty("width", NullValueHandling = NullValueHandling.Ignore)] public double? Width;
            [JsonProperty("offset", NullValueHandling = NullValueHandling.Ignore)] public double? Offset;
            // bands built before 2026-12-08: read, never written again
            [JsonProperty("follow", NullValueHandling = NullValueHandling.Ignore)] public bool? Follow;
            [JsonProperty("inset", NullValueHandling = NullValueHandling.Ignore)] public double? Inset;

            /// <summary>The old fields moved to the new ones: follow is Contour, inset is Offset, no position is Top.</summary>
            public Options Normal()
            {
                if (Contour == null) Contour = Follow ?? true;
                if (Offset == null) Offset = Inset ?? 0.5;
                Position = PositionOf(Position);
                Follow = null; Inset = null;
                return this;
            }
        }

        /// <summary>One of <see cref="Positions"/> for a stored or typed word (Top when unknown).</summary>
        internal static string PositionOf(string s)
        {
            var t = (s ?? "").Trim();
            return Positions.FirstOrDefault(p => string.Equals(p, t, StringComparison.OrdinalIgnoreCase)) ?? "Top";
        }

        internal static Options ReadOptions(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonConvert.DeserializeObject<Options>(json)?.Normal(); } catch { return null; }
        }

        private static bool Flag(string key, bool fallback) => ToolSettings.Switch(key, fallback);

        /// <summary>Remembers a dialog's on/off choice on this PC only (as on/off or 1/0, as it was saved before).</summary>
        private static void KeepOn(string key, bool on) => ToolSettings.RememberSwitch(key, on);

        // ------------------------------------------------------------------ the section box

        /// <summary>"Band section box": a box to draw one section of a band in, beside the selection (or mid-page).</summary>
        internal static void NewBox(ToolArgs a)
        {
            double w = Math.Max(0.25, ToolSettings.Number(BoxWidthKey, 3));
            double h = Math.Max(0.1, ToolSettings.Number(BoxHeightKey, 1.5));
            if (a.Ctrl)
            {
                var f = ToolDialogs.Form("Band section box", "The size of one section of the band.",
                    new FormField { Key = "w", Label = "Width (one repeat)", Kind = "length", Value = w, Min = 0.25, Max = 120 },
                    new FormField { Key = "h", Label = "Height (across the band)", Kind = "length", Value = h, Min = 0.1, Max = 48 });
                if (f == null) return;
                w = Convert.ToDouble(f["w"], CultureInfo.InvariantCulture);
                h = Convert.ToDouble(f["h"], CultureInfo.InvariantCulture);
                ToolSettings.RememberNumber(BoxWidthKey, w);
                ToolSettings.RememberNumber(BoxHeightKey, h);
            }
            ToolKit.Run("Band section box", d =>
            {
                Layer layer;
                try { layer = SectionsLayer(d.ActivePage); } catch { layer = ShapesDraw.Layer(d); }
                var (x, y) = ShapesDraw.Spot(d, w, h, 3);
                var box = layer.CreateRectangle2(x, y, w, h);
                box.Fill.ApplyNoFill();
                box.Outline.SetProperties(0.02, Color: ShapesDraw.Navy);
                box.Name = "Band section box";
                ToolKit.SetTag(box, BoxTag, "1");
                ToolKit.SetTag(box, ShapesDraw.PlotTag, "omit");
                ToolKit.SetTag(box, Pieces.PieceTag, "0");
                ShapesDraw.Select(d, new[] { box });
            });
        }

        // ------------------------------------------------------------------ building

        private static bool IsBox(Shape s) => ToolKit.GetTag(s, BoxTag) != null;

        /// <summary>The layer section boxes and the sections drawn in them are kept on: seen and edited on screen, never
        /// printed (so not on proofs). The shapes are also tagged "omit" so plot pages and cut files leave them out.</summary>
        public const string SectionsLayerName = "Band sections";

        private static Layer SectionsLayer(Page page)
        {
            Layer l = null;
            try { l = page.Layers.Find(SectionsLayerName); } catch { }
            if (l == null) l = page.CreateLayer(SectionsLayerName);
            try { if (!l.Visible) l.Visible = true; } catch { }
            try { if (!l.Editable) l.Editable = true; } catch { }
            try { if (l.Printable) l.Printable = false; } catch { }
            return l;
        }

        /// <summary>Keeps a section box or section shape off proofs, plots and cut files, and out of the piece list.</summary>
        private static void KeepAside(Shape s, Layer sections)
        {
            try { ToolKit.SetTag(s, ShapesDraw.PlotTag, "omit"); }
            catch (Exception ex) { Log.Write("shapes: band section not tagged to leave off plots: " + ex.Message); }
            try { ToolKit.SetTag(s, Pieces.PieceTag, "0"); }
            catch (Exception ex) { Log.Write("shapes: band section not tagged as not a piece: " + ex.Message); }
            if (sections != null && !SameLayer(s, sections)) { try { s.MoveToLayer(sections); } catch (Exception ex) { Log.Write("shapes: band section not moved: " + ex.Message); } }
        }

        private static Options ReadBand(Shape s) => ReadOptions(ToolKit.GetTag(s, BandTag));

        private static Shape ById(Page page, int id)
        {
            if (id == 0) return null;
            try
            {
                foreach (Shape s in page.Shapes.FindShapes())
                    if (s.StaticID == id) return s;
            }
            catch { }
            return null;
        }

        /// <summary>Bands on the page built from this section box.</summary>
        private static List<Shape> BandsOf(Page page, int boxId)
        {
            var list = new List<Shape>();
            try
            {
                foreach (Layer l in page.Layers)
                {
                    if (l.IsSpecialLayer) continue;
                    foreach (Shape s in l.Shapes)
                    {
                        var o = ReadBand(s);
                        if (o != null && o.Box == boxId) list.Add(s);
                    }
                }
            }
            catch { }
            return list;
        }

        /// <summary>The shapes inside the section box (by their middles), top level, not the box itself.</summary>
        private static List<Shape> Section(Page page, Shape box)
        {
            var b = ShapesDraw.Box(box);
            var list = new List<Shape>();
            foreach (Layer l in page.Layers)
            {
                try { if (l.IsSpecialLayer || !l.Visible || l.Master) continue; } catch { continue; }
                foreach (Shape s in l.Shapes)
                {
                    try
                    {
                        if (s.StaticID == box.StaticID || IsBox(s) || ReadBand(s) != null || Pieces.IsJoint(s)) continue;
                        if (s.Type == cdrShapeType.cdrGuidelineShape) continue;
                        var c = ShapesDraw.Box(s);
                        double cx = c.X + c.W / 2, cy = c.Y + c.H / 2;
                        if (cx < b.X || cx > b.X + b.W || cy < b.Y || cy > b.Y + b.H) continue;
                        if (c.W > b.W * 1.5 || c.H > b.H * 1.5) continue;     // a piece behind the box, not the section
                        list.Add(s);
                    }
                    catch { }
                }
            }
            return list;
        }

        /// <summary>
        /// The piece's outline (owner, 2026-12-08: a Shape Builder piece is a group; its child closed curve with the largest
        /// area is the part outline): the line and the shape it came from. Inches; call inside ToolKit.Run or Look.
        /// </summary>
        private static (ShapesLine Line, Shape Source) OutlineOf(Shape piece)
        {
            var own = ShapesLine.FromShape(piece);
            if (own != null && own.Closed) return (own, piece);
            if (!ToolKit.IsGroup(piece)) return (null, null);
            // review, owner 2026-12-08 ("bands along bases"): a group holding more than one Shape Builder part (the whole stone:
            // tablet, base and sub-base) does not say which piece the band goes on; the largest would quietly be the tablet
            // (a piece's wings are parts of the same piece: "p2-wingL" belongs to "p2")
            var pieces = new HashSet<string>(StringComparer.Ordinal);
            foreach (var leaf in ToolKit.Leaves(piece))
            {
                try
                {
                    var tag = ToolKit.GetTag(leaf, ShapesBuilder.Tag);
                    if (string.IsNullOrEmpty(tag)) continue;
                    var o = JObject.Parse(tag);
                    if ((string)o["view"] == "end") continue;         // an end view is a picture of a part, not another piece
                    var id = (string)o["pieceId"] ?? ((string)o["partId"] ?? (string)o["part"] ?? "").Split('-')[0];
                    pieces.Add(((string)o["stone"] ?? "") + "|" + id);
                }
                catch { }
            }
            if (pieces.Count > 1) throw new ToolStop("The shape picked holds " + pieces.Count + " pieces of the stone. Pick the one piece the band goes on: hold Ctrl and click it inside the stone, then Shift+click the section box.");
            ShapesLine best = null; Shape src = null; double area = 0;
            foreach (var leaf in ToolKit.Leaves(piece))
            {
                try
                {
                    if (IsBox(leaf) || ReadBand(leaf) != null) continue;
                    var l = ShapesLine.FromShape(leaf);
                    if (l == null || !l.Closed) continue;
                    double a = Math.Abs(l.SignedArea);
                    if (a > area) { area = a; best = l; src = leaf; }
                }
                catch { }
            }
            return (best, src);
        }

        /// <summary>"Build band…": tiles the section in the selected section box over the selected piece (or rebuilds a band).</summary>
        internal static void Build(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the band section box and the piece the band goes on (or a band to build again).");
            Options opt = null;
            int boxId = 0, pieceId = 0;
            double boxH = 1.5;
            ToolKit.Look(d =>
            {
                var shapes = new List<Shape>();
                foreach (Shape s in sel) shapes.Add(s);
                var band = shapes.Select(s => (S: s, O: ReadBand(s))).FirstOrDefault(x => x.O != null);
                var box = shapes.FirstOrDefault(IsBox);
                if (box == null && band.O != null)
                {
                    opt = band.O; boxId = band.O.Box; pieceId = band.O.Piece;
                    var ob = ById(d.ActivePage, boxId);
                    if (ob != null) boxH = ShapesDraw.Box(ob).H;
                    return 0;
                }
                if (box == null) throw new ToolStop("Select the band section box too. Make one with Band section box, draw one section inside it, then select the box and the piece.");
                boxId = box.StaticID;
                var bb = ShapesDraw.Box(box);
                boxH = bb.H;
                Shape piece = null; double area = 0;
                foreach (var s in shapes)
                {
                    if (s.StaticID == boxId || IsBox(s) || ReadBand(s) != null) continue;
                    var c = ShapesDraw.Box(s);
                    double cx = c.X + c.W / 2, cy = c.Y + c.H / 2;
                    bool inBox = cx >= bb.X && cx <= bb.X + bb.W && cy >= bb.Y && cy <= bb.Y + bb.H && c.W <= bb.W * 1.5;
                    if (inBox) continue;
                    if (c.W * c.H > area) { area = c.W * c.H; piece = s; }
                }
                var old = BandsOf(d.ActivePage, boxId).Select(ReadBand).FirstOrDefault();
                if (piece != null) pieceId = piece.StaticID;
                else if (old != null) pieceId = old.Piece;
                else throw new ToolStop("Select the piece the band goes on too (hold Shift and click it).");
                opt = old;
                return 0;
            });

            double setWidth = ToolSettings.Number(WidthKey, 0);
            opt = opt ?? new Options
            {
                Centered = Flag(CenteredKey, true), Mirror = Flag(MirrorKey, false), Gap = ToolSettings.Number(GapKey, 0),
                Position = PositionOf(ToolSettings.Text(PositionKey, "Top")), Contour = Flag(ContourKey, true),
                Offset = ToolSettings.Number(OffsetKey, 0.5), Width = setWidth > 0 ? setWidth : (double?)null
            }.Normal();
            int posIndex = Math.Max(0, Array.IndexOf(Positions, PositionOf(opt.Position)));
            var f = ToolDialogs.Form("Build band", "Repeats the section drawn in the box into a full band, edge to edge on the piece.",
                new FormField { Key = "position", Label = "Position", Kind = "choice", Options = Positions, Value = posIndex },
                new FormField { Key = "contour", Label = "Contour", Kind = "check", Value = opt.Contour ?? true,
                                Help = "Follow the outline of the stone (odd, curved or tapered sides). Off: always straight." },
                new FormField { Key = "width", Label = "Width", Kind = "length", Value = opt.Width ?? boxH, Min = 0.05, Max = 48,
                                Help = "Across the band. The section is stretched to it (starts at the section box's height)." },
                new FormField { Key = "offset", Label = "Offset", Kind = "length", Value = opt.Offset ?? 0.5, Min = -48, Max = 48,
                                Help = "From the chosen edge to the band. For Middle, from the centre (+ = up)." },
                new FormField { Key = "layout", Label = "Layout", Kind = "choice", Options = new[] { "Centered (from the middle, both ways)", "One-way (from one end to the other)" }, Value = opt.Centered ? 0 : 1 },
                new FormField { Key = "gap", Label = "Gap between sections", Kind = "length", Value = opt.Gap, Min = -12, Max = 48 },
                new FormField { Key = "mirror", Label = "Mirror the left half (centered only)", Kind = "check", Value = opt.Mirror });
            if (f == null) return;
            double typedWidth = Convert.ToDouble(f["width"], CultureInfo.InvariantCulture);
            opt = new Options
            {
                Box = boxId, Piece = pieceId,
                Position = Positions[Math.Max(0, Math.Min(Positions.Length - 1, Convert.ToInt32(f["position"])))],
                Contour = (bool)f["contour"],
                // the section box's own height is not kept as a number, so a taller box later still sets the width
                Width = Math.Abs(typedWidth - boxH) < 1e-4 ? (double?)null : typedWidth,
                Offset = Convert.ToDouble(f["offset"], CultureInfo.InvariantCulture),
                Centered = Convert.ToInt32(f["layout"]) == 0, Mirror = (bool)f["mirror"],
                Gap = Convert.ToDouble(f["gap"], CultureInfo.InvariantCulture)
            };
            KeepOn(CenteredKey, opt.Centered);
            KeepOn(ContourKey, opt.Contour == true);
            KeepOn(MirrorKey, opt.Mirror);
            ToolSettings.RememberText(PositionKey, opt.Position);
            ToolSettings.RememberNumber(OffsetKey, opt.Offset ?? 0.5);
            ToolSettings.RememberNumber(GapKey, opt.Gap);

            int count = 0;
            ToolKit.Run("Build band", d =>
            {
                var page = d.ActivePage;
                var box = ById(page, opt.Box);
                var piece = ById(page, opt.Piece);
                if (box == null) throw new ToolStop("The band section box is not on this page any more. Make a new one with Band section box.");
                if (piece == null) throw new ToolStop("The piece this band was built on is not on this page any more. Select the section box and the piece.");
                var section = Section(page, box);
                if (section.Count == 0) throw new ToolStop("The section box is empty. Draw one section inside it first.");
                var bb = ShapesDraw.Box(box);
                double w = bb.W, h = bb.H;
                double width = opt.Width ?? h;

                var (outline, outlineShape) = OutlineOf(piece);
                if (outline == null) throw new ToolStop("The piece has no closed outline for the band. Pick the piece itself (its outline), not text or an open line.");
                var plan = Plan(outline, opt, w, width);
                if (plan.Refusal != null) throw new ToolStop(plan.Refusal);
                var path = plan.Path;
                // straight and not stretched: the section is placed as it is (text stays text); else each copy is bent
                bool rigid = !plan.Bends && Math.Abs(width - h) < 1e-4;
                var models = rigid ? null : section.Select(s => ToolKit.Leaves(s).Select(ReadCurve).ToList()).ToList();

                var layer = ShapesDraw.Editable(piece) ? piece.Layer : ShapesDraw.Layer(d);
                var made = new List<Shape>();
                Shape clip = null;
                try
                {
                    foreach (var s in plan.Centers)
                    {
                        bool mirror = opt.Centered && opt.Mirror && s < plan.Middle - 1e-6;
                        var tops = new List<Shape>();
                        for (int j = 0; j < section.Count; j++)
                        {
                            var c = section[j].Duplicate(0, 0);
                            foreach (var leaf in ToolKit.Leaves(c)) { try { ToolKit.SetTag(leaf, ShapesDraw.PlotTag, null); } catch { } }   // the band is art; only its source is kept aside
                            try { ToolKit.SetTag(c, ShapesDraw.PlotTag, null); } catch { }
                            if (!SameLayer(c, layer)) { try { c.MoveToLayer(layer); } catch { } }
                            if (rigid) PlaceRigid(c, path, s, w, bb, mirror);
                            else Bend(d, c, models[j], path.Band(s - w / 2, s + w / 2, width), bb, mirror);
                            tops.Add(c);
                        }
                        made.Add(tops.Count == 1 ? tops[0] : ShapesDraw.Group(tops, "Band section"));
                    }
                    var group = ShapesDraw.Group(made, "Band");
                    made.Clear(); made.Add(group);
                    // owner, 2026-12-08: the band always reaches edge to edge: it runs past both ends and is PowerClipped into
                    // a copy of the piece's outline with no outline and no fill (still editable: Edit PowerClip)
                    var src = outlineShape ?? piece;
                    Curve curve = null;
                    try { curve = src.Type == cdrShapeType.cdrCurveShape ? src.Curve : src.DisplayCurve; } catch { }
                    if (curve == null) throw new ToolStop("The piece's outline could not be copied to hold the band.");
                    clip = layer.CreateCurve(curve);
                    clip.Fill.ApplyNoFill();
                    try { clip.Outline.SetNoOutline(); } catch { }
                    clip.Name = "Band";
                    group.AddToPowerClip(clip, cdrTriState.cdrFalse);
                }
                catch
                {
                    foreach (var m in made) { try { m.Delete(); } catch { } }
                    try { clip?.Delete(); } catch { }
                    throw;
                }
                var old = BandsOf(page, opt.Box);
                ToolKit.SetTag(clip, BandTag, JsonConvert.SerializeObject(opt));
                ToolKit.SetTag(clip, Pieces.PieceTag, "0");
                try { clip.OrderFrontOf(piece); } catch { }
                foreach (var o in old) { try { o.Delete(); } catch (Exception ex) { Log.Write("shapes: old band not deleted: " + ex.Message); } }
                // the box and the section stay for rebuilding, but off proofs, plots and cut files
                Layer aside = null;
                try { aside = SectionsLayer(page); } catch (Exception ex) { Log.Write("shapes: band sections layer not made: " + ex.Message); }
                KeepAside(box, aside);
                foreach (var src in section) KeepAside(src, aside);
                ShapesDraw.Select(d, new[] { clip });
                count = plan.Centers.Count;
            });
            Log.Write("shapes: band built, " + count + " sections (" + opt.Position + (opt.Contour == true ? ", contour" : ", straight") + ")");
        }

        private static bool SameLayer(Shape s, Layer l)
        {
            try { var a = s.Layer; return a != null && a.Name == l.Name && a.Page.Index == l.Page.Index; } catch { return false; }
        }

        // ------------------------------------------------------------------ placing one section

        /// <summary>The section copy moved, mirrored and turned as it is (the band is straight and not stretched).</summary>
        private static void PlaceRigid(Shape tile, ShapesLine path, double s, double w, (double X, double Y, double W, double H) bb, bool mirror)
        {
            var p = path.At(s);
            var t = path.Direction(s, w);
            double angle = Math.Atan2(t.TY, t.TX) * 180 / Math.PI;
            double bcx = bb.X + bb.W / 2, bcy = bb.Y + bb.H / 2;
            tile.Move(p.X - bcx, p.Y - bcy);
            if (mirror)
            {
                var tb = ShapesDraw.Box(tile);
                double gcx = tb.X + tb.W / 2;
                tile.Flip(cdrFlipAxes.cdrFlipHorizontal);
                var nb = ShapesDraw.Box(tile);
                tile.Move(2 * (p.X - gcx) + (gcx - (nb.X + nb.W / 2)), 0);
            }
            if (Math.Abs(angle) > 1e-3) tile.RotateEx(angle, p.X, p.Y);
        }

        /// <summary>One segment of a curve: a line, or a bezier with its two handles.</summary>
        internal struct Seg
        {
            public bool Curve;
            public double X0, Y0, C1X, C1Y, C2X, C2Y, X1, Y1;
        }

        /// <summary>A shape's outline as segments, per sub-path (null for a picture or a shape with no curve).</summary>
        internal sealed class CurveModel
        {
            public readonly List<(List<Seg> Segs, bool Closed)> Subs = new List<(List<Seg>, bool)>();
        }

        private static CurveModel ReadCurve(Shape s)
        {
            try
            {
                if (s.Type == cdrShapeType.cdrBitmapShape || s.Type == cdrShapeType.cdrGroupShape) return null;
                var curve = s.Type == cdrShapeType.cdrCurveShape ? s.Curve : s.DisplayCurve;
                if (curve == null) return null;
                var m = new CurveModel();
                foreach (SubPath sp in curve.SubPaths)
                {
                    var list = new List<Seg>();
                    foreach (Segment g in sp.Segments)
                    {
                        var seg = new Seg { X0 = g.StartNode.PositionX, Y0 = g.StartNode.PositionY, X1 = g.EndNode.PositionX, Y1 = g.EndNode.PositionY };
                        if (g.Type == cdrSegmentType.cdrCurveSegment)
                        {
                            seg.Curve = true;
                            seg.C1X = g.StartingControlPointX; seg.C1Y = g.StartingControlPointY;
                            seg.C2X = g.EndingControlPointX; seg.C2Y = g.EndingControlPointY;
                        }
                        list.Add(seg);
                    }
                    if (list.Count > 0) m.Subs.Add((list, sp.Closed));
                }
                return m.Subs.Count > 0 ? m : null;
            }
            catch (Exception ex) { Log.Write("shapes: band section shape not read as a curve: " + ex.Message); return null; }
        }

        /// <summary>
        /// The section copy bent along the band (owner, 2026-12-08: with Contour on each section follows the outline, not a
        /// rigid turn): every shape in it is made a curve and its nodes and handles are carried through the band's map.
        /// A picture cannot bend: it is moved and turned to its place instead.
        /// </summary>
        private static void Bend(Document doc, Shape tile, List<CurveModel> models, Func<double, double, (double X, double Y)> band,
                                 (double X, double Y, double W, double H) bb, bool mirror)
        {
            Func<double, double, (double X, double Y)> map = (x, y) =>
            {
                double u = (x - bb.X) / bb.W, v = (y - bb.Y) / bb.H;
                if (mirror) u = 1 - u;
                return band(u, v);
            };
            var leaves = ToolKit.Leaves(tile).ToList();
            for (int i = 0; i < leaves.Count; i++)
            {
                var leaf = leaves[i];
                var m = i < models.Count ? models[i] : null;
                if (m == null) { MoveAlong(leaf, map, bb); continue; }
                try
                {
                    var path = Warp(m, map, Math.Max(0.1, bb.W / 12));
                    if (leaf.Type != cdrShapeType.cdrCurveShape) leaf.ConvertToCurves();
                    leaf.Curve.CopyAssign(path.ToCurve(doc));
                }
                catch (Exception ex)
                {
                    Log.Write("shapes: a band section shape was not bent, it was moved instead: " + ex.Message);
                    MoveAlong(leaf, map, bb);
                }
            }
        }

        // a shape that cannot bend: its middle goes where the map puts it, turned with the band there
        private static void MoveAlong(Shape s, Func<double, double, (double X, double Y)> map, (double X, double Y, double W, double H) bb)
        {
            try
            {
                var b = ShapesDraw.Box(s);
                double cx = b.X + b.W / 2, cy = b.Y + b.H / 2, du = Math.Max(0.01, bb.W / 20);
                var to = map(cx, cy);
                var a = map(cx - du, cy); var c = map(cx + du, cy);
                double angle = Math.Atan2(c.Y - a.Y, c.X - a.X) * 180 / Math.PI;
                s.Move(to.X - cx, to.Y - cy);
                if (Math.Abs(angle) > 1e-3) s.RotateEx(angle, to.X, to.Y);
            }
            catch (Exception ex) { Log.Write("shapes: a band section shape was not placed: " + ex.Message); }
        }

        /// <summary>
        /// A curve carried through a map (pure): each segment is cut into pieces about <paramref name="step"/> long and each
        /// piece's ends and handles are mapped, so straight lines bend with the band too. Lines become beziers.
        /// </summary>
        internal static ShapesPath Warp(CurveModel m, Func<double, double, (double X, double Y)> map, double step)
        {
            var path = new ShapesPath();
            foreach (var (segs, closed) in m.Subs)
            {
                if (segs.Count == 0) continue;
                var p0 = map(segs[0].X0, segs[0].Y0);
                path.MoveTo(p0.X, p0.Y);
                foreach (var g in segs)
                {
                    double c1x, c1y, c2x, c2y;
                    if (g.Curve) { c1x = g.C1X; c1y = g.C1Y; c2x = g.C2X; c2y = g.C2Y; }
                    else
                    {
                        c1x = g.X0 + (g.X1 - g.X0) / 3; c1y = g.Y0 + (g.Y1 - g.Y0) / 3;
                        c2x = g.X0 + 2 * (g.X1 - g.X0) / 3; c2y = g.Y0 + 2 * (g.Y1 - g.Y0) / 3;
                    }
                    double chord = Math.Sqrt((g.X0 - c1x) * (g.X0 - c1x) + (g.Y0 - c1y) * (g.Y0 - c1y))
                                 + Math.Sqrt((c1x - c2x) * (c1x - c2x) + (c1y - c2y) * (c1y - c2y))
                                 + Math.Sqrt((c2x - g.X1) * (c2x - g.X1) + (c2y - g.Y1) * (c2y - g.Y1));
                    int k = Math.Max(1, Math.Min(64, (int)Math.Ceiling(chord / Math.Max(1e-3, step))));
                    for (int j = 0; j < k; j++)
                    {
                        double t0 = (double)j / k, t1 = (double)(j + 1) / k;
                        var q = SubBezier(g.X0, g.Y0, c1x, c1y, c2x, c2y, g.X1, g.Y1, t0, t1);
                        var a = map(q[2], q[3]); var b = map(q[4], q[5]); var e = map(q[6], q[7]);
                        path.CurveTo(a.X, a.Y, b.X, b.Y, e.X, e.Y);
                    }
                }
                if (closed) path.Close();
            }
            return path;
        }

        // the part of a cubic bezier from t0 to t1, as its 4 points (x0 y0 c1x c1y c2x c2y x1 y1)
        private static double[] SubBezier(double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3, double t0, double t1)
        {
            (double, double) P(double t)
            {
                double u = 1 - t;
                return (u * u * u * x0 + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x3,
                        u * u * u * y0 + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t * t * t * y3);
            }
            (double, double) D(double t)
            {
                double u = 1 - t;
                return (3 * u * u * (x1 - x0) + 6 * u * t * (x2 - x1) + 3 * t * t * (x3 - x2),
                        3 * u * u * (y1 - y0) + 6 * u * t * (y2 - y1) + 3 * t * t * (y3 - y2));
            }
            var a = P(t0); var b = P(t1); var da = D(t0); var db = D(t1);
            double s = (t1 - t0) / 3;
            return new[] { a.Item1, a.Item2, a.Item1 + da.Item1 * s, a.Item2 + da.Item2 * s, b.Item1 - db.Item1 * s, b.Item2 - db.Item2 * s, b.Item1, b.Item2 };
        }

        // ------------------------------------------------------------------ where the band goes (pure)

        internal sealed class BandPlan
        {
            /// <summary>The middle of the band, carried on past both ends of the piece.</summary>
            public ShapesLine Path;
            /// <summary>Where the sections' middles go along <see cref="Path"/>.</summary>
            public List<double> Centers = new List<double>();
            /// <summary>The middle of the piece's own run along the path (a centered band starts there; mirroring is left of it).</summary>
            public double Middle;
            /// <summary>The path is not one straight line (the sections are bent along it).</summary>
            public bool Bends;
            public string Refusal;
        }

        /// <summary>
        /// The band's path and its sections (owner, 2026-12-08), pure. Contour on: the side of the outline at the position
        /// (Top/Bottom/Left/Right: <see cref="ShapesLine.EdgeRun"/>; Middle: halfway between the top and the bottom) moved
        /// in by Offset + Width/2 (Middle: up by Offset). Contour off: a straight line across the whole piece at that edge.
        /// Either way the path is carried on straight past both ends (across for Top, Middle and Bottom, up and down for
        /// Left and Right) and the sections run on past the piece by one more each side, so the clipped band reaches edge
        /// to edge. Top, Middle and Bottom run left to right (the section stands upright), Left and Right bottom to top.
        /// </summary>
        internal static BandPlan Plan(ShapesLine outline, Options opt, double w, double width)
        {
            var plan = new BandPlan();
            if (outline == null || !outline.Closed) { plan.Refusal = "The piece has no closed outline for the band."; return plan; }
            opt = opt ?? new Options();
            var pos = PositionOf(opt.Position);
            bool contour = opt.Contour ?? opt.Follow ?? true;
            double off = opt.Offset ?? opt.Inset ?? 0.5;
            double into = off + width / 2;
            var box = outline.Box();
            bool across = pos == "Top" || pos == "Middle" || pos == "Bottom";
            ShapesLine core;
            if (contour)
            {
                var ccw = outline.Ccw();
                switch (pos)
                {
                    case "Top": core = Run(ccw, 0, 1, true)?.Offset(-into); break;
                    case "Bottom": core = Run(ccw, 0, -1, true)?.Offset(into); break;
                    case "Left": core = Run(ccw, -1, 0, false)?.Offset(-into); break;
                    case "Right": core = Run(ccw, 1, 0, false)?.Offset(into); break;
                    default:
                        var mid = ShapesLine.Halfway(Run(ccw, 0, 1, true), Run(ccw, 0, -1, true));
                        core = mid == null ? null : new ShapesLine(mid.P.Select(p => (p.X, p.Y + off)), false);
                        break;
                }
                if (core == null || core.Length < 0.05) { plan.Refusal = "The piece has no " + pos.ToLowerInvariant() + " edge for the band to follow. Turn Contour off for a straight band."; return plan; }
            }
            else
            {
                // review, owner 2026-12-08: a straight Top band sits under the lowest point of the top between Offset in from each
                // side (as bands built before 2026-12-08 did), so on a serp or round top it stays whole on the stone instead of
                // being cut off at the shoulders, and an old straight band rebuilt stays where it was
                double topY = box.T;
                if (pos == "Top")
                {
                    var run = outline.TopRun();
                    var inSpan = run?.P.Where(q => q.X >= box.L + off - 1e-6 && q.X <= box.R - off + 1e-6).ToList();
                    if (inSpan != null && inSpan.Count > 0) topY = inSpan.Min(q => q.Y);
                }
                double y = pos == "Top" ? topY - into : pos == "Bottom" ? box.B + into : (box.B + box.T) / 2 + off;
                double x = pos == "Left" ? box.L + into : box.R - into;
                core = across ? new ShapesLine(new[] { (box.L, y), (box.R, y) }, false) : new ShapesLine(new[] { (x, box.B), (x, box.T) }, false);
            }
            double period = w + opt.Gap;
            if (period <= 0.01) { plan.Refusal = "The gap is too far below zero: the sections would sit on top of each other."; return plan; }
            double reach = (box.R - box.L) + (box.T - box.B) + 2 * period + w;
            plan.Path = across ? core.Extended(reach, 1, 0) : core.Extended(reach, 0, 1);
            plan.Bends = contour && !Straight(core);
            double start = reach, len = core.Length;
            plan.Middle = start + len / 2;
            // the sections laid out on the piece's own run, then on along the carried-on ends while any part of a section is
            // still over the piece's box, and one more each side
            var raw = Centers(plan.Path.Length, w, period, opt.Centered, start, len);
            bool Over(double s)
            {
                foreach (var t in new[] { s - w / 2, s, s + w / 2 })
                {
                    var p = plan.Path.At(t);
                    if (p.X >= box.L - width && p.X <= box.R + width && p.Y >= box.B - width && p.Y <= box.T + width) return true;
                }
                return false;
            }
            int first = raw.FindIndex(Over), last = raw.FindLastIndex(Over);
            if (first < 0) { plan.Refusal = "The band is not over the piece at this offset. Make the offset smaller."; return plan; }
            first = Math.Max(0, first - 1); last = Math.Min(raw.Count - 1, last + 1);
            plan.Centers = raw.GetRange(first, last - first + 1);
            if (plan.Centers.Count > 600) { plan.Refusal = "That would be " + plan.Centers.Count + " sections. Make the section box wider."; return plan; }
            return plan;
        }

        // one side of the outline, the way the band runs it: across left to right, or up from bottom to top
        private static ShapesLine Run(ShapesLine ccw, double dx, double dy, bool across)
        {
            var r = ccw.EdgeRun(dx, dy);
            if (r == null || r.P.Count < 2) return null;
            var a = r.P[0]; var b = r.P[r.P.Count - 1];
            bool flip = across ? b.X < a.X : b.Y < a.Y;
            return flip ? r.Reversed() : r;
        }

        // every point of the line on the straight line through its ends
        private static bool Straight(ShapesLine l)
        {
            if (l.P.Count < 3) return true;
            var a = l.P[0]; var b = l.P[l.P.Count - 1];
            double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9) return true;
            return l.P.All(p => Math.Abs((p.X - a.X) * dy - (p.Y - a.Y) * dx) / len < 1e-3);
        }

        /// <summary>Where the middles of the sections go along a band <paramref name="len"/> long.</summary>
        internal static List<double> Centers(double len, double w, double period, bool centered)
        {
            var list = new List<double>();
            const double eps = 1e-6;
            if (w > len + eps || period <= 0) return list;
            if (!centered)
            {
                for (double s = w / 2; s + w / 2 <= len + eps; s += period) list.Add(s);
                return list;
            }
            double mid = len / 2;
            list.Add(mid);
            for (int k = 1; ; k++)
            {
                double right = mid + k * period;
                if (right + w / 2 > len + eps) break;
                list.Add(right);
                list.Insert(0, mid - k * period);
            }
            return list;
        }

        /// <summary>
        /// Owner, 2026-12-08: the sections over a whole path <paramref name="total"/> long, laid out from the piece's own
        /// run (<paramref name="start"/>, <paramref name="len"/> long): centered from its middle, one-way from its start.
        /// Every place along the path is covered (the caller keeps those over the piece).
        /// </summary>
        internal static List<double> Centers(double total, double w, double period, bool centered, double start, double len)
        {
            var list = new List<double>();
            if (period <= 0 || total <= 0) return list;
            double anchor = centered ? start + len / 2 : start + w / 2;
            double s = anchor;
            while (s - period + w / 2 >= 0) s -= period;
            for (; s - w / 2 <= total && list.Count < 5000; s += period) list.Add(s);
            return list;
        }

        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var one = Centers(10, 3, 3, false);
            Check(one.Count == 3 && Math.Abs(one[0] - 1.5) < 1e-9 && Math.Abs(one[2] - 7.5) < 1e-9, "one-way: 3 sections from the left end");
            var mid = Centers(10, 3, 3, true);
            Check(mid.Count == 3 && Math.Abs(mid[1] - 5) < 1e-9 && Math.Abs(mid[0] - 2) < 1e-9, "centered: 3 sections round the middle");
            var gap = Centers(10, 2, 2.5, true);
            Check(gap.Count == 3, "centered with a gap: 3 sections (got " + gap.Count + ")");
            Check(Centers(2, 3, 3, true).Count == 0, "too short: none");
            try { SelfTest17(Check); } catch (Exception ex) { fails.Add("band round 17 checks threw: " + ex.Message); }
            return fails;
        }

        // owner, 2026-12-08: positions, contour, edge to edge
        private static void SelfTest17(Action<bool, string> Check)
        {
            bool N(double a, double b, double eps) => Math.Abs(a - b) <= eps;

            // a serp (French curve) top on a 24 x 18 die: the top is steep right at its shoulders
            var serp = new List<(double, double)> { (24, 0), (0, 0) };
            for (int i = 0; i <= 800; i++) { double x = 24.0 * i / 800; serp.Add((x, 18 + 6 * Math.Sqrt(Math.Sin(Math.PI * x / 24)))); }
            var die = new ShapesLine(serp, true);
            var top = Run(die.Ccw(), 0, 1, true);
            Check(top != null && N(top.P[0].X, 0, 0.05) && N(top.P[0].Y, 18, 0.05) && N(top.P[top.P.Count - 1].X, 24, 0.05) && N(top.P[top.P.Count - 1].Y, 18, 0.05),
                  "band top run reaches both shoulders of a serp top");
            var tp = Plan(die, new Options { Position = "Top", Contour = true, Offset = 0.5 }, 3, 1.5);
            Check(tp.Refusal == null && tp.Bends && tp.Centers.Count > 0, "band along a serp top: bent sections");
            if (tp.Refusal == null)
            {
                var a = tp.Path.At(tp.Centers[0] - 1.5); var b = tp.Path.At(tp.Centers[tp.Centers.Count - 1] + 1.5);
                Check(a.X <= 0 && b.X >= 24, "band along a serp top runs past both sides (" + a.X.ToString("0.##") + " to " + b.X.ToString("0.##") + ")");
            }

            // convex sides (28 wide at the bulge, 24 at top and bottom): a Middle band covers the outline's whole width
            var cvx = new List<(double, double)> { (2, 0), (26, 0) };
            for (int i = 1; i < 200; i++) { double y = 24.0 * i / 200; cvx.Add((26 + 2 * Math.Sin(Math.PI * y / 24), y)); }
            cvx.Add((26, 24)); cvx.Add((2, 24));
            for (int i = 199; i >= 1; i--) { double y = 24.0 * i / 200; cvx.Add((2 - 2 * Math.Sin(Math.PI * y / 24), y)); }
            var convex = new ShapesLine(cvx, true);
            var cb = convex.Box();
            var mp = Plan(convex, new Options { Position = "Middle", Contour = true, Offset = 0 }, 3, 1.5);
            if (mp.Refusal != null) Check(false, "middle band on convex sides: " + mp.Refusal);
            else
            {
                var a = mp.Path.At(mp.Centers[0] - 1.5); var b = mp.Path.At(mp.Centers[mp.Centers.Count - 1] + 1.5);
                Check(a.X <= cb.L && b.X >= cb.R, "convex sides: the band covers the outline's bounds (" + a.X.ToString("0.##") + " to " + b.X.ToString("0.##") + ")");
                Check(N(mp.Path.At(mp.Middle).Y, 12, 0.05), "middle band halfway up");
            }

            // a taper on the left (0,0) up to (4,24): a Left band with Contour follows the side, Offset + Width/2 in from it
            var taper = new ShapesLine(new[] { (0.0, 0.0), (24.0, 0.0), (24.0, 24.0), (4.0, 24.0) }, true);
            var lp = Plan(taper, new Options { Position = "Left", Contour = true, Offset = 0.5 }, 3, 1.5);
            if (lp.Refusal != null) Check(false, "left band on a taper: " + lp.Refusal);
            else
            {
                double sl = Math.Sqrt(4 * 4 + 24 * 24), worst = 0;
                for (double s = lp.Middle - 8; s <= lp.Middle + 8; s += 0.5)
                {
                    var p = lp.Path.At(s);
                    double dist = (24 * p.X - 4 * p.Y) / sl;      // from the line through (0,0) and (4,24), + to the right (inside)
                    worst = Math.Max(worst, Math.Abs(dist - 1.25));
                }
                Check(worst <= 0.05, "left band follows a tapered side within 0.05 in (off by " + worst.ToString("0.###") + ")");
                Check(lp.Path.P[lp.Path.P.Count - 1].Y > lp.Path.P[0].Y, "left band runs bottom to top");
            }

            // Contour off: straight across, whatever the top
            // (review, owner 2026-12-08: under the lowest point of the top 0.5 in from each side: the serp there is 19.55 high)
            var sp = Plan(die, new Options { Position = "Top", Contour = false, Offset = 0.5 }, 3, 1.5);
            Check(sp.Refusal == null && !sp.Bends && sp.Path.P.All(p => N(p.Y, sp.Path.P[0].Y, 1e-9)) && N(sp.Path.P[0].Y + 0.75, 19.05, 0.05),
                  "contour off: a straight band under the top (" + (sp.Path?.P[0].Y + 0.75)?.ToString("0.###") + ")");
            // an old straight band (follow off, inset 1.5) rebuilt where the old builder put it: the serp 1.5 in from the sides
            // is 20.65 high, less the inset and half the 1.5 section
            var oldStraight = Plan(die, ReadOptions("{\"box\":1,\"piece\":2,\"follow\":false,\"inset\":1.5}"), 3, 1.5);
            Check(oldStraight.Refusal == null && N(oldStraight.Path.P[0].Y, 20.65 - 1.5 - 0.75, 0.02),
                  "an old straight band stays where it was (" + oldStraight.Path?.P[0].Y.ToString("0.###") + ")");

            // review, owner 2026-12-08, the owner's stone: a French curve top meeting convex sides at a sharp corner of about 25
            // degrees. The Top run ends at the two top corners, not part way down a side.
            var fc = new List<(double, double)> { (2, 0), (26, 0) };
            for (int i = 1; i < 200; i++) { double y = 24.0 * i / 200; fc.Add((26 + 2 * Math.Sin(Math.PI * y / 24), y)); }
            for (int i = 0; i <= 400; i++) { double x = 26 - 24.0 * i / 400; fc.Add((x, 24 + 9.24 * Math.Sin(Math.PI * (x - 2) / 24))); }
            for (int i = 199; i >= 1; i--) { double y = 24.0 * i / 200; fc.Add((2 - 2 * Math.Sin(Math.PI * y / 24), y)); }
            var fcTop = Run(new ShapesLine(fc, true).Ccw(), 0, 1, true);
            Check(fcTop != null && N(fcTop.P[0].X, 2, 0.05) && N(fcTop.P[0].Y, 24, 0.05) && N(fcTop.P[fcTop.P.Count - 1].X, 26, 0.05) && N(fcTop.P[fcTop.P.Count - 1].Y, 24, 0.05),
                  "French curve top on convex sides: the top run ends at the top corners" + (fcTop == null ? "" : " (" + fcTop.P[0].X.ToString("0.##") + "," + fcTop.P[0].Y.ToString("0.##") + " to " + fcTop.P[fcTop.P.Count - 1].X.ToString("0.##") + "," + fcTop.P[fcTop.P.Count - 1].Y.ToString("0.##") + ")"));

            // tapered-in sides (4 in over 24) with round top corners: the Top run stays on the top, not down the sides
            var rt = new List<(double, double)> { (0, 0), (24, 0) };
            for (int i = 0; i <= 50; i++) { double t = i / 50.0; rt.Add(((1 - t) * (1 - t) * 22.5 + 2 * (1 - t) * t * 22 + t * t * 20, (1 - t) * (1 - t) * 18 + 2 * (1 - t) * t * 24 + t * t * 24)); }
            for (int i = 0; i <= 50; i++) { double t = i / 50.0; rt.Add(((1 - t) * (1 - t) * 4 + 2 * (1 - t) * t * 2 + t * t * 1.5, (1 - t) * (1 - t) * 24 + 2 * (1 - t) * t * 24 + t * t * 18)); }
            var rtTop = Run(new ShapesLine(rt, true).Ccw(), 0, 1, true);
            Check(rtTop != null && rtTop.P.All(p => p.Y > 20), "round top corners on a taper: the top run does not go down the sides" + (rtTop == null ? "" : " (lowest " + rtTop.P.Min(p => p.Y).ToString("0.##") + ")"));
            var vp = Plan(taper, new Options { Position = "Right", Contour = false, Offset = 0 }, 3, 2);
            Check(vp.Refusal == null && vp.Path.P.All(p => N(p.X, 23, 1e-9)), "contour off on the right: a straight upright band");

            // a band built before 2026-12-08 still loads: follow is Contour, inset is Offset, it sits at the Top
            var old = ReadOptions("{\"box\":12,\"piece\":34,\"centered\":true,\"follow\":false,\"mirror\":true,\"inset\":1.5,\"gap\":0.25}");
            Check(old != null && old.Box == 12 && old.Piece == 34 && old.Contour == false && N(old.Offset ?? -1, 1.5, 1e-9) && old.Position == "Top" && old.Mirror && N(old.Gap, 0.25, 1e-9),
                  "an old band's options load");
            var round = ReadOptions(JsonConvert.SerializeObject(new Options { Position = "Left", Contour = true, Offset = 2, Width = 1 }.Normal()));
            Check(round != null && round.Position == "Left" && round.Contour == true && N(round.Offset ?? 0, 2, 1e-9) && N(round.Width ?? 0, 1, 1e-9), "new band options round trip");
            Check(!JsonConvert.SerializeObject(old).Contains("\"follow\""), "old fields are not written again");

            // bending: a straight line across the section box bends with a curved band
            var arc = new ShapesLine(Enumerable.Range(0, 101).Select(i => { double t = Math.PI * i / 100; return (10 * Math.Cos(Math.PI - t), 10 * Math.Sin(t)); }), false);
            var model = new CurveModel();
            model.Subs.Add((new List<Seg> { new Seg { X0 = 0, Y0 = 0.5, X1 = 3, Y1 = 0.5 } }, false));
            var band = arc.Band(arc.Length / 2 - 1.5, arc.Length / 2 + 1.5, 1);
            var warped = Warp(model, (x, y) => band(x / 3, y / 1), 0.25);
            var svg = warped.ToSvg();
            Check(svg.Contains("C"), "a straight section line is bent along the band");
        }
    }
}
