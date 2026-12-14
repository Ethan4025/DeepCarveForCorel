using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The band builder's section frame (docs\BandBuilder-Plan.md, B5 step 4; 2026-12-14). "Design my own section": the
    /// tool puts a small frame next to the stone, the band's real height and a length the designer chooses, and the
    /// designer draws one section inside it with normal CorelDRAW tools. "The frame is the only place the tool looks, so
    /// notes and lettering nearby are never picked up by mistake" (plan, part A). A second frame of kind "centre" holds a
    /// centre piece (a cross, say); the pattern is fitted on each side of it.
    ///
    /// The frame is a plain rectangle on the "Band sections" layer (seen and edited on screen, never printed), tagged
    /// DeepCarveBandSection with its record (<see cref="Record"/>: a GUID, never a StaticID, so a copy-paste keeps its
    /// link), left off plots and cut files and out of the piece list. <see cref="Read"/> reads the art drawn in it ONCE into
    /// the pure model (<see cref="BandGeometry.Art"/>); everything after that is pure C#.
    /// </summary>
    internal static class BandSection
    {
        /// <summary>The frame's tag (and the tag of the group the frame and its art are kept in once a band is built).</summary>
        public const string Tag = "DeepCarveBandSection";
        /// <summary>The new band record's tag (plan B2); its shapes are never read as section art.</summary>
        public const string BandRecordTag = "DeepCarveSunkBand";

        /// <summary>A section frame's record, kept as JSON in <see cref="Tag"/>.</summary>
        internal sealed class Record
        {
            [JsonProperty("v")] public int V = 1;
            [JsonProperty("id")] public string Id;
            /// <summary>"section" (repeated along the band) or "centre" (the centre piece).</summary>
            [JsonProperty("kind")] public string Kind = "section";
            /// <summary>The frame's size when it was made: along the band, across it (inches).</summary>
            [JsonProperty("w")] public double W;
            [JsonProperty("h")] public double H;

            public string ToJson() => JsonConvert.SerializeObject(this);

            /// <summary>The record in a tag, or null when there is none or it cannot be read.</summary>
            public static Record Parse(string json)
            {
                if (string.IsNullOrWhiteSpace(json)) return null;
                try
                {
                    var r = JsonConvert.DeserializeObject<Record>(json);
                    if (r == null || string.IsNullOrEmpty(r.Id)) return null;
                    if (r.Kind != "centre") r.Kind = "section";
                    return r;
                }
                catch (Exception ex) { Log.Write("bands: a section frame record was not read: " + ex.Message); return null; }
            }
        }

        // ------------------------------------------------------------------ which shapes are the section (pure)

        /// <summary>
        /// True when a shape with box <paramref name="b"/> is part of the section in <paramref name="frame"/> (pure, x y
        /// at the bottom-left): its middle is inside the frame and all of it is inside the frame grown by half the frame's
        /// height at the left and right (art that runs on into the next section, a vine say) and by a quarter of it at the top
        /// and bottom. A note or lettering beside or above the frame, or the stone behind it, is not.
        /// </summary>
        internal static bool Belongs((double X, double Y, double W, double H) frame, (double X, double Y, double W, double H) b)
        {
            double cx = b.X + b.W / 2, cy = b.Y + b.H / 2;
            if (cx < frame.X || cx > frame.X + frame.W || cy < frame.Y || cy > frame.Y + frame.H) return false;
            double mx = frame.H * 0.5, my = frame.H * 0.25, e = 1e-9;
            return b.X >= frame.X - mx - e && b.X + b.W <= frame.X + frame.W + mx + e
                && b.Y >= frame.Y - my - e && b.Y + b.H <= frame.Y + frame.H + my + e;
        }

        // ------------------------------------------------------------------ the frame

        /// <summary>The page's "Band sections" layer (ShapesBand.SectionsLayerName, which PlotDraw also knows): made when
        /// missing, kept visible and editable, never printed.</summary>
        internal static Layer SectionsLayer(Page page)
        {
            Layer l = null;
            try { l = page.Layers.Find(ShapesBand.SectionsLayerName); }
            catch (Exception ex) { Log.Write("bands: the band sections layer was not looked up: " + ex.Message); }
            if (l == null) l = page.CreateLayer(ShapesBand.SectionsLayerName);
            try { if (!l.Visible) l.Visible = true; } catch (Exception ex) { Log.Write("bands: band sections layer not shown: " + ex.Message); }
            try { if (!l.Editable) l.Editable = true; } catch (Exception ex) { Log.Write("bands: band sections layer not unlocked: " + ex.Message); }
            try { if (l.Printable) l.Printable = false; } catch (Exception ex) { Log.Write("bands: band sections layer not set to non-printing: " + ex.Message); }
            return l;
        }

        /// <summary>
        /// A new section frame, <paramref name="length"/> along the band by <paramref name="height"/> across (the band's real
        /// height), beside the selection (or mid-page), on the "Band sections" layer. Call inside ToolKit.Run.
        /// </summary>
        internal static Shape NewFrame(Document d, double length, double height, bool centre, out Record record)
        {
            if (!(length > 0) || !(height > 0)) throw new ToolStop("The section frame needs a length and a height.");
            var layer = SectionsLayer(d.ActivePage);
            var (x, y) = ShapesDraw.Spot(d, length, height, 3);
            var frame = layer.CreateRectangle2(x, y, length, height);
            frame.Fill.ApplyNoFill();
            frame.Outline.SetProperties(0.01, Color: ShapesDraw.Navy);
            frame.Name = centre ? "Band centre piece frame" : "Band section frame";
            record = new Record { Id = Guid.NewGuid().ToString("N"), Kind = centre ? "centre" : "section", W = length, H = height };
            ToolKit.SetTag(frame, Tag, record.ToJson());
            KeepAside(frame);
            return frame;
        }

        /// <summary>Keeps a frame (or its group) off proofs, plots and cut files, and out of the piece list.</summary>
        internal static void KeepAside(Shape s)
        {
            try { ToolKit.SetTag(s, ShapesDraw.PlotTag, "omit"); }
            catch (Exception ex) { Log.Write("bands: section not tagged to leave off plots: " + ex.Message); }
            try { ToolKit.SetTag(s, Pieces.PieceTag, "0"); }
            catch (Exception ex) { Log.Write("bands: section not tagged as not a piece: " + ex.Message); }
        }

        /// <summary>The frame record on a shape (a frame, or the group it is kept in), or null.</summary>
        internal static Record RecordOf(Shape s) => s == null ? null : Record.Parse(ToolKit.GetTag(s, Tag));

        private static bool IsFrame(Shape s) => !ToolKit.IsGroup(s) && RecordOf(s) != null;

        /// <summary>The frame with this id on the page (any layer, inside groups too), or null.</summary>
        internal static Shape FindFrame(Page page, string id)
        {
            if (page == null || string.IsNullOrEmpty(id)) return null;
            try
            {
                foreach (Shape s in page.Shapes.FindShapes())
                {
                    if (!IsFrame(s)) continue;
                    if (RecordOf(s).Id == id) return s;
                }
            }
            catch (Exception ex) { Log.Write("bands: section frames not searched: " + ex.Message); }
            return null;
        }

        // ------------------------------------------------------------------ reading the art (once)

        /// <summary>
        /// Reads the art drawn in a section frame into the pure model, in inches from the frame's bottom-left corner. Call
        /// inside ToolKit.Run (text is converted to curves on a temporary copy, which is removed again; the original text is
        /// never changed). Stops with a plain message for a picture or a PowerClip in the section (neither can be repeated
        /// as a sunk pattern). Groups are read shape by shape. A shape with no fill and no outline is left out (noted).
        /// The art is the frame's own group (once a band is built the frame and its art are grouped) plus the top-level
        /// shapes on the page that <see cref="Belongs"/> to the frame.
        /// <paramref name="lookOnly"/> is for the band window's live preview (plan B5 step 6: no COM work that makes an undo
        /// step on every change): nothing is made, so text is read by its drawn curve (DisplayCurve, as the 3D proof reads
        /// it) instead of a converted copy, and it may run inside ToolKit.Look. Text whose drawn curve cannot be read is left
        /// out of the preview (noted).
        /// </summary>
        internal static BandGeometry.Art Read(Shape frame, bool lookOnly = false)
        {
            var rec = RecordOf(frame);
            if (rec == null) throw new ToolStop("That is not a band section frame.");
            var fb = ShapesDraw.Box(frame);
            var art = new BandGeometry.Art { W = fb.W, H = fb.H };
            foreach (var top in Candidates(frame, fb))
                foreach (var leaf in ToolKit.Leaves(top))
                {
                    if (IsFrame(leaf)) continue;
                    ReadLeaf(leaf, fb, art, lookOnly);
                }
            return art;
        }

        /// <summary>
        /// Keeps a section aside once a band is built from it (plan part A step 8 and B2): the frame and the art drawn in it
        /// are moved to the "Band sections" layer (never printed) and grouped, the group tagged with the frame's record and
        /// left off plots, proofs and the piece list, so the art is never taken for carving on the stone and the band can be
        /// changed later. A frame already in its group keeps it; art drawn in it since is moved aside loose (it is still
        /// read: <see cref="Belongs"/>). Call inside ToolKit.Run. Never stops the tool: what could not be moved is logged
        /// and said in <paramref name="notes"/>.
        /// </summary>
        internal static void Keep(Shape frame, List<string> notes)
        {
            var rec = RecordOf(frame);
            if (rec == null) return;
            Page page;
            try { page = frame.Page; }
            catch (Exception ex) { Log.Write("bands: the section frame's page was not read: " + ex.Message); return; }
            var fb = ShapesDraw.Box(frame);
            Shape group = null;
            try { group = frame.ParentGroup; } catch (Exception ex) { Log.Write("bands: section frame's group not read: " + ex.Message); }
            bool grouped = group != null && RecordOf(group) != null;
            var loose = new List<Shape>();
            foreach (var s in Candidates(frame, fb))
            {
                Shape parent = null;
                try { parent = s.ParentGroup; } catch (Exception ex) { Log.Write("bands: a section shape's group was not read: " + ex.Message); }
                if (grouped && parent != null && parent.StaticID == group.StaticID) continue;
                loose.Add(s);
            }
            Layer layer;
            try { layer = SectionsLayer(page); }
            catch (Exception ex) { Log.Write("bands: the band sections layer was not made: " + ex.Message); notes?.Add("The section could not be moved to the Band sections layer: keep it off the stone."); return; }
            bool missed = false;
            void Aside(Shape s)
            {
                try { if (s.Layer == null || s.Layer.Name != layer.Name) s.MoveToLayer(layer); }
                catch (Exception ex) { missed = true; Log.Write("bands: a section shape was not moved to the band sections layer: " + ex.Message); }
            }
            if (grouped)
            {
                foreach (var s in loose) { Aside(s); KeepAside(s); }
            }
            else
            {
                var all = new List<Shape> { frame };
                all.AddRange(loose);
                foreach (var s in all) Aside(s);
                Shape g = null;
                try { g = all.Count > 1 ? ShapesDraw.Group(all, frame.Name) : null; }
                catch (Exception ex) { Log.Write("bands: the section was not grouped with its frame: " + ex.Message); }
                if (g != null && g.StaticID != frame.StaticID)
                {
                    ToolKit.SetTag(g, Tag, rec.ToJson());
                    KeepAside(g);
                }
                else foreach (var s in loose) KeepAside(s);
            }
            if (missed) notes?.Add("Some of the section's shapes could not be moved to the Band sections layer (a locked layer?). Move them there so they are not carved on the stone.");
        }

        /// <summary>The frame with this id in the drawing: on <paramref name="first"/>, else on any page. Null when none.</summary>
        internal static Shape FindFrame(Document d, Page first, string id)
        {
            var f = FindFrame(first, id);
            if (f != null || d == null) return f;
            try
            {
                foreach (Page p in d.Pages)
                {
                    if (first != null && p.Index == first.Index) continue;
                    f = FindFrame(p, id);
                    if (f != null) return f;
                }
            }
            catch (Exception ex) { Log.Write("bands: the pages were not searched for a section frame: " + ex.Message); }
            return null;
        }

        // the frame's group's other shapes, then the loose top-level shapes over the frame
        private static List<Shape> Candidates(Shape frame, (double X, double Y, double W, double H) fb)
        {
            var list = new List<Shape>();
            var seen = new HashSet<int>();
            Shape group = null;
            try { group = frame.ParentGroup; } catch (Exception ex) { Log.Write("bands: section frame's group not read: " + ex.Message); }
            if (group != null && RecordOf(group) != null)
            {
                foreach (Shape s in group.Shapes)
                    if (!IsFrame(s)) { list.Add(s); seen.Add(StaticId(s)); }
                seen.Add(StaticId(group));
            }
            Page page = null;
            try { page = frame.Page; } catch (Exception ex) { Log.Write("bands: section frame's page not read: " + ex.Message); }
            if (page == null) return list;
            foreach (Layer l in page.Layers)
            {
                try { if (l.IsSpecialLayer || !l.Visible || l.Master || ShapesPreview.IsPreviewLayer(l)) continue; }
                catch (Exception ex) { Log.Write("bands: a layer was not looked at for section art: " + ex.Message); continue; }
                foreach (Shape s in l.Shapes)
                {
                    try
                    {
                        if (seen.Contains(StaticId(s)) || Skip(s)) continue;
                        if (!Belongs(fb, ShapesDraw.Box(s))) continue;
                        list.Add(s); seen.Add(StaticId(s));
                    }
                    catch (Exception ex) { Log.Write("bands: a shape was not looked at for section art: " + ex.Message); }
                }
            }
            return list;
        }

        // only to list a shape once while reading (never stored: links go by GUID in tags, plan B2)
        private static int StaticId(Shape s)
        {
            try { return s.StaticID; }
            catch (Exception ex) { Log.Write("bands: a shape's id was not read: " + ex.Message); return 0; }
        }

        // never section art: frames, bands (new and old), section boxes, joints, guidelines, Shape Builder parts
        private static bool Skip(Shape s)
        {
            if (s.Type == cdrShapeType.cdrGuidelineShape) return true;
            if (RecordOf(s) != null) return true;
            if (ToolKit.GetTag(s, BandRecordTag) != null || ToolKit.GetTag(s, BandModel.PartTag) != null || ToolKit.GetTag(s, ShapesBand.BandTag) != null || ToolKit.GetTag(s, ShapesBand.BoxTag) != null) return true;
            if (ToolKit.GetTag(s, ShapesBuilder.Tag) != null) return true;
            return Pieces.IsJoint(s);
        }

        private static void ReadLeaf(Shape leaf, (double X, double Y, double W, double H) fb, BandGeometry.Art art, bool lookOnly)
        {
            cdrShapeType type;
            try { type = leaf.Type; }
            catch (Exception ex) { Log.Write("bands: a section shape's type was not read: " + ex.Message); art.Notes.Add("A shape could not be read and was left out."); return; }
            if (type == cdrShapeType.cdrBitmapShape)
                throw new ToolStop("The section has a picture in it. A band pattern must be drawn shapes: trace the picture (or delete it) and try again.");
            PowerClip pc = null;
            try { pc = leaf.PowerClip; } catch (Exception ex) { Log.Write("bands: a section shape's PowerClip was not read: " + ex.Message); }
            bool clipped = false;
            try { clipped = pc != null && pc.Shapes.Count > 0; } catch (Exception ex) { Log.Write("bands: a section PowerClip's contents were not counted: " + ex.Message); }
            if (clipped) throw new ToolStop("The section has a PowerClip in it. Take the shapes out of the PowerClip (Object > PowerClip > Extract Contents) and try again.");

            var (fill, filled) = FillOf(leaf);
            var (width, color) = OutlineOf(leaf);
            if (!filled && !(width > 0)) { art.Notes.Add("A shape with no fill and no outline was left out."); return; }

            Curve curve = null;
            Shape copy = null;
            try
            {
                if (type == cdrShapeType.cdrTextShape && lookOnly)
                {
                    // the live preview makes nothing: the text's drawn curve
                    try { curve = leaf.DisplayCurve; }
                    catch (Exception ex) { Log.Write("bands: a section text's drawn curve was not read: " + ex.Message); }
                    if (curve == null) { art.Notes.Add("Text in the section shows on the band once it is built."); return; }
                }
                else if (type == cdrShapeType.cdrTextShape)
                {
                    copy = leaf.Duplicate();
                    copy.ConvertToCurves();
                    curve = copy.Curve;
                }
                else curve = type == cdrShapeType.cdrCurveShape ? leaf.Curve : leaf.DisplayCurve;
                if (curve == null) { art.Notes.Add("A shape of a kind the band cannot read (" + type + ") was left out."); return; }
                var item = new BandGeometry.ArtItem { Style = BandGeometry.StyleKey(fill, width, color), Filled = filled, Outline = width };
                foreach (SubPath sp in curve.SubPaths)
                {
                    var sub = new BandGeometry.Sub { Closed = sp.Closed };
                    foreach (Segment g in sp.Segments)
                    {
                        double x0 = g.StartNode.PositionX - fb.X, y0 = g.StartNode.PositionY - fb.Y;
                        double x1 = g.EndNode.PositionX - fb.X, y1 = g.EndNode.PositionY - fb.Y;
                        sub.Segs.Add(g.Type == cdrSegmentType.cdrCurveSegment
                            ? BandGeometry.Seg.Bezier(x0, y0, g.StartingControlPointX - fb.X, g.StartingControlPointY - fb.Y,
                                                      g.EndingControlPointX - fb.X, g.EndingControlPointY - fb.Y, x1, y1)
                            : BandGeometry.Seg.Line(x0, y0, x1, y1));
                    }
                    if (sub.Segs.Count > 0) item.Subs.Add(sub);
                }
                if (item.Subs.Count > 0) art.Items.Add(item);
            }
            catch (Exception ex)
            {
                Log.Write("bands: a section shape was not read as a curve: " + ex.Message);
                art.Notes.Add("A shape could not be read as a curve and was left out.");
            }
            finally
            {
                if (copy != null) { try { copy.Delete(); } catch (Exception ex) { Log.Write("bands: the text copy was not removed: " + ex.Message); } }
            }
        }

        private static (string Fill, bool Filled) FillOf(Shape s)
        {
            try
            {
                if (!s.CanHaveFill) return (null, false);
                var t = s.Fill.Type;
                if (t == cdrFillType.cdrNoFill) return (null, false);
                if (t == cdrFillType.cdrUniformFill) return (WindowRead.Hex(s.Fill.UniformColor) ?? "uniform", true);
                return (t.ToString(), true);
            }
            catch (Exception ex) { Log.Write("bands: a section shape's fill was not read: " + ex.Message); return (null, false); }
        }

        private static (double Width, string Color) OutlineOf(Shape s)
        {
            try
            {
                if (!s.CanHaveOutline || s.Outline.Type == cdrOutlineType.cdrNoOutline) return (0, null);
                return (s.Outline.Width, WindowRead.Hex(s.Outline.Color));
            }
            catch (Exception ex) { Log.Write("bands: a section shape's outline was not read: " + ex.Message); return (0, null); }
        }
    }
}
