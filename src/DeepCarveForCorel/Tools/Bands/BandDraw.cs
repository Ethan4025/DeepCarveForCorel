using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Draws a band on a stone piece and draws it again from its record (docs\BandBuilder-Plan.md, B3 and B5 steps 2 and
    /// 5; 2026-12-14). All the geometry is worked out in pure C# first (BandGeometry, BandModel); CorelDRAW is only asked
    /// for a few curves per band and the welds that cut them:
    ///   1. The strip: one closed curve, the strip polygon intersected with the piece's outline (so slanted or curved sides
    ///      cut its ends exactly), frosted (K10) and tagged "Sunk panel" (as PanelsBuilder's sunk panel). It carries the
    ///      band's record (tag DeepCarveSunkBand).
    ///   2. The pattern: per style of the section, ONE curve: the sections' shapes in layers that never overlap
    ///      (BandModel.Layers), the layers welded together (so a vine that runs on into the next section has no seam), then
    ///      intersected with the cut strip. Real curves: no PowerClip (the 3D proof and FaceVector skip PowerClips), no
    ///      envelope, blend or Fit to Path. Its finish is the band's own choice (owner, 2026-12-14): left standing polished
    ///      (K30, "Polish letter in panel") or blasted down into the band floor (K100, "Double sinkage").
    ///   3. The strip and the pattern are grouped ("Band"). The group carries no engraving type of its own, so each part
    ///      keeps its own in the 3D proof.
    /// Every shape made is tagged DeepCarveSunkBandPart ("&lt;role&gt; &lt;band id&gt;") and is not a granite piece.
    /// Rebuilding finds the band by the shape picked (never by a box's StaticID), so only that band is replaced; a pasted
    /// copy that shares its id with another band on the page gets a new id first (plan B2: old problems 5 and 6).
    /// The name is not part of the band builder (owner, 2026-12-14: "After placing the band we will add in the name").
    /// </summary>
    internal static class BandDraw
    {
        /// <summary>What <see cref="Draw"/> made: the band's top shape (its group, or the strip alone for a plain band),
        /// the repeat summary for the band window and notes in plain words.</summary>
        internal sealed class Made
        {
            public Shape Top;
            public Shape Strip;
            public string Summary;
            public readonly List<string> Notes = new List<string>();
        }

        /// <summary>
        /// Draws a band on <paramref name="piece"/> from <paramref name="rec"/> (a new id is given when it has none). Call
        /// inside ToolKit.Run (one undo step). Stops with a plain message when the band cannot be drawn; nothing is left
        /// half made.
        /// </summary>
        internal static Made Draw(Document d, BandKeys.Piece piece, BandRecord rec)
        {
            if (piece?.Line == null || piece.Source == null) throw new ToolStop("Pick the stone the band goes on: its outline, or the Shape Builder piece.");
            if (rec == null) throw new ToolStop("The band has no settings.");
            if (string.IsNullOrEmpty(rec.Id)) rec.Id = BandRecord.NewId();
            if (rec.Piece == null) rec.Piece = piece.Ref;
            // a band on a face page whose face is Rock Pitch is refused whatever the wrap choice (band builder review,
            // 2026-12-14: "On this end only" drew a frosted band on a pitched end with no word; plan part A, end bands 5)
            if (!string.IsNullOrEmpty(piece.Ref?.FaceKey))
            {
                var rock = BandWrap.RockWords(PageOf(piece.Source));
                if (rock != null) throw new ToolStop(rock);
            }
            var strip = BandModel.StripFor(rec, piece.Line);
            if (strip.Refusal != null) throw new ToolStop(strip.Refusal);
            // owner, 2026-12-14 (answer 6): priced by its running length along the middle line (SbBands reads it at Request Quote)
            rec.Length = Math.Round(strip.Length, 3);

            var notes = new List<string>();
            List<PatternRun> runs = null;
            Shape frame = null;
            string summary = "Plain band";
            if (rec.Patterned)
            {
                var (art, centre, f) = ArtFor(d, PageOf(piece.Source) ?? d.ActivePage, rec, notes);
                frame = f;
                var plan = BandModel.Pattern(strip, rec, art, centre);
                if (plan.Refusal != null) throw new ToolStop(plan.Refusal);
                summary = plan.Summary;
                notes.AddRange(plan.Notes);
                runs = plan.Styles.Select(x => new PatternRun { Style = x }).ToList();
            }
            var made = DrawOn(d, piece, rec, strip.Polygon, runs, summary);
            made.Notes.InsertRange(0, notes);
            KeepFrames(d, PageOf(piece.Source), rec, frame, made.Notes);
            Log.Write("bands: band " + rec.Id + " drawn (" + rec.Place + ", " + (made.Summary ?? "plain") + ")");
            return made;
        }

        /// <summary>One style of a band's pattern to draw, maybe only between two x's (a wrapped full ring kept at exact size
        /// is cut where its two ends meet: BandRing.Run).</summary>
        internal sealed class PatternRun
        {
            public BandModel.StyleRun Style;
            public (double X0, double X1)? Clip;
        }

        /// <summary>
        /// Draws one band's shapes on a piece from a strip polygon and pattern runs already worked out (plan B3; the one place
        /// a band's shapes are made, for a band on one face and for each piece of a wrapped band, BandWrap): the strip is
        /// cut to the piece's outline, each style's runs (clipped first when they say so) are welded into one curve and cut
        /// to the strip, the record goes on the strip, and the band is grouped and put in front of its stone. Call inside
        /// ToolKit.Run; nothing is left half made when it stops.
        /// </summary>
        internal static Made DrawOn(Document d, BandKeys.Piece piece, BandRecord rec, IList<(double X, double Y)> polygon, IList<PatternRun> runs, string summary)
        {
            if (piece?.Line == null || piece.Source == null) throw new ToolStop("Pick the stone the band goes on: its outline, or the Shape Builder piece.");
            var outline = LinesGeometry.PathOf(piece.Source);
            if (outline == null) throw new ToolStop("The stone's outline could not be read.");
            var cut = EmblemClip.Weld(BandGeometry.PolygonPath(polygon).ToCurve(d), outline, cdrWeldMethod.cdrWeldMethodIntersect);
            if (!EmblemClip.HasArea(cut)) throw new ToolStop("The band could not be cut to the stone's outline. Check the band's place and height, and that the stone's outline is one closed shape.");

            var made = new Made { Summary = summary };
            var layer = ShapesDraw.Editable(piece.Source) ? piece.Source.Layer : ShapesDraw.Layer(d);
            var shapes = new List<Shape>();
            try
            {
                // 1. the strip
                var s = layer.CreateCurve(cut.GetCopy());   // cut is used again below, to cut the pattern
                shapes.Add(s);
                var sf = BandModel.StripFinish();
                Finish(s, sf.K, sf.Engrave, BandModel.StripRole, rec.Id, "Band");
                made.Strip = s;

                // 2. the pattern: one curve per style (its clipped runs welded in), cut to the strip
                if (runs != null && runs.Count > 0)
                {
                    var pf = BandModel.PatternFinish(rec.Raised);
                    var (bl, bb, br, bt) = piece.Line.Box();
                    int lost = 0;
                    foreach (var style in runs.Where(r => r?.Style != null).GroupBy(r => r.Style.Style ?? ""))
                    {
                        Curve acc = null;
                        foreach (var run in style)
                        {
                            var c = StyleCurve(d, layer, run.Style);
                            if (c == null) continue;
                            if (run.Clip != null)
                            {
                                var (x0, x1) = run.Clip.Value;
                                if (!(x1 > x0)) continue;
                                var box = new List<(double X, double Y)> { (x0, bb - 10), (x1, bb - 10), (x1, bt + 10), (x0, bt + 10) };
                                c = EmblemClip.Weld(c, BandGeometry.PolygonPath(box).ToCurve(d), cdrWeldMethod.cdrWeldMethodIntersect);
                                if (c == null) { lost++; continue; }
                                if (!EmblemClip.HasArea(c)) continue;
                            }
                            acc = acc == null ? c : Union(acc, c);
                        }
                        if (acc == null) continue;
                        var inBand = EmblemClip.Weld(acc, cut, cdrWeldMethod.cdrWeldMethodIntersect);
                        if (inBand == null) { lost++; continue; }
                        if (!EmblemClip.HasArea(inBand)) continue;    // all of this style is off the stone
                        var p = layer.CreateCurve(inBand);
                        shapes.Add(p);
                        Finish(p, pf.K, pf.Engrave, BandModel.PatternRole, rec.Id, "Band pattern");
                    }
                    if (lost > 0) throw new ToolStop("CorelDRAW could not cut the pattern to the band (" + lost + (lost == 1 ? " part" : " parts") + "). Try a simpler section, or fewer sections.");
                }

                // 3. the band, in front of its stone
                ToolKit.SetTag(s, BandModel.Tag, rec.ToJson());
                made.Top = shapes.Count > 1 ? ShapesDraw.Group(shapes, "Band") : s;
                if (made.Top != s)
                {
                    ToolKit.SetTag(made.Top, BandModel.PartTag, BandModel.PartValue(BandModel.GroupRole, rec.Id));
                    ToolKit.SetTag(made.Top, Pieces.PieceTag, "0");
                }
                // in front of the stone's top shape (a Shape Builder part sits in its stone's group: never into that group)
                try { made.Top.OrderFrontOf(Outermost(piece.Source)); }
                catch (Exception ex) { Log.Write("bands: the band was not put in front of its stone: " + ex.Message); }
            }
            catch
            {
                foreach (var m in shapes) { try { m.Delete(); } catch (Exception ex) { Log.Write("bands: a half-made band shape was not removed: " + ex.Message); } }
                throw;
            }
            return made;
        }

        /// <summary>The section frame (and centre piece frame) are kept aside once a band is made from them (plan part A step 8).</summary>
        internal static void KeepFrames(Document d, Page page, BandRecord rec, Shape frame, List<string> notes)
        {
            if (frame != null) BandSection.Keep(frame, notes);
            if (rec.Patterned && rec.Pattern.CentreId != null)
            {
                var cf = BandSection.FindFrame(d, page ?? d.ActivePage, rec.Pattern.CentreId);
                if (cf != null) BandSection.Keep(cf, notes);
            }
        }

        /// <summary>
        /// Draws a band again (plan B5 steps 2 and 7): <paramref name="picked"/> is any shape of the band (its group, strip
        /// or pattern). Its record is read from the strip, or <paramref name="changed"/> is used (the band window's new
        /// settings; the band keeps its id). Its piece is found again by the record (BandKeys.Find), the new band is put
        /// where the old one was in the stacking order and the old one is removed. When another band on the page shares
        /// this band's id (a pasted copy), this one gets a new id first, so the other is never touched. Call inside
        /// ToolKit.Run.
        /// A wrapped end band (or a band whose new settings wrap it, or no longer do) is drawn again on every face page it is
        /// on, by its id (BandWrap.Redraw, plan B5 step 8). <paramref name="on"/>: the piece to draw on instead of the one the
        /// record names (a face page brought up to date by the Shape Builder: its new face outline, SbFaces).
        /// </summary>
        internal static Made Rebuild(Document d, Shape picked, BandRecord changed = null, BandKeys.Piece on = null)
        {
            var top = TopOf(picked);
            if (top == null) throw new ToolStop("That is not a band. Select a band made with the Band tool.");
            var strip = StripOf(top);
            var rec = strip == null ? null : BandRecord.Parse(ToolKit.GetTag(strip, BandModel.Tag));
            if (rec == null) throw new ToolStop("This band's settings could not be read. Delete it and build a new one.");
            var page = PageOf(top) ?? d.ActivePage;
            if (changed != null)
            {
                var keepPiece = rec.Piece;
                var id = rec.Id;
                rec = Newtonsoft.Json.JsonConvert.DeserializeObject<BandRecord>(changed.ToJson());
                rec.Id = id;
                rec = BandRecord.Parse(rec.ToJson()) ?? rec;   // its words put right
                rec.Id = id;
                if (rec.Piece == null) rec.Piece = keepPiece;
            }
            var was = BandRecord.Parse(ToolKit.GetTag(strip, BandModel.Tag));
            if (rec.Wrap != null || was?.Wrap != null) return BandWrap.Redraw(d, top, was, rec);
            int same = Tops(page).Count(t => t.Id == rec.Id);
            if (same > 1)
            {
                rec.Id = BandRecord.NewId();
                Log.Write("bands: a pasted band shared its id; the band rebuilt now has the new id " + rec.Id);
            }
            (double X, double Y)? near = null;
            try { var b = ShapesDraw.Box(strip); near = (b.X + b.W / 2, b.Y + b.H / 2); }
            catch (Exception ex) { Log.Write("bands: the old strip's box was not read: " + ex.Message); }
            var piece = on ?? BandKeys.Find(page, rec.Piece, near);
            if (on?.Ref != null) rec.Piece = on.Ref;   // a linked copy drawn again on its face page now names that page
            if (piece == null) throw new ToolStop("The stone this band was built on is not on this page any more. Select the stone and build the band again.");
            var made = Draw(d, piece, rec);
            try { made.Top.OrderFrontOf(top); }
            catch (Exception ex) { Log.Write("bands: the new band was not put where the old one was: " + ex.Message); }
            top.Delete();
            return made;
        }

        // ------------------------------------------------------------------ finding bands

        /// <summary>The band a shape belongs to: its top shape (the band's group, or a plain band's strip), or null.</summary>
        internal static Shape TopOf(Shape s)
        {
            Shape top = null;
            for (var cur = s; cur != null;)
            {
                var (role, _) = BandModel.ReadPart(ToolKit.GetTag(cur, BandModel.PartTag));
                if (role == BandModel.GroupRole) return cur;
                if (role != null && top == null) top = cur;
                Shape parent = null;
                try { parent = cur.ParentGroup; } catch (Exception ex) { Log.Write("bands: a shape's group was not read: " + ex.Message); }
                cur = parent;
            }
            return top != null && BandModel.ReadPart(ToolKit.GetTag(top, BandModel.PartTag)).Role == BandModel.StripRole ? top : null;
        }

        /// <summary>The strip of a band (its top shape, or the strip in its group), or null.</summary>
        internal static Shape StripOf(Shape top)
        {
            if (top == null) return null;
            if (ToolKit.GetTag(top, BandModel.Tag) != null) return top;
            foreach (var leaf in ToolKit.Leaves(top))
                if (ToolKit.GetTag(leaf, BandModel.Tag) != null) return leaf;
            return null;
        }

        /// <summary>Every band on the page: its top shape and id (a pasted copy shares its id with its original).</summary>
        internal static List<(Shape Top, string Id)> Tops(Page page)
        {
            var list = new List<(Shape, string)>();
            if (page == null) return list;
            try
            {
                foreach (Shape s in page.Shapes.FindShapes())
                {
                    var (role, id) = BandModel.ReadPart(ToolKit.GetTag(s, BandModel.PartTag));
                    if (role == BandModel.GroupRole) { list.Add((s, id)); continue; }
                    if (role != BandModel.StripRole) continue;
                    // a plain band is its strip alone; a strip inside a band's group is listed with the group
                    Shape parent = null;
                    try { parent = s.ParentGroup; } catch (Exception ex) { Log.Write("bands: a strip's group was not read: " + ex.Message); }
                    if (parent == null || BandModel.ReadPart(ToolKit.GetTag(parent, BandModel.PartTag)).Role != BandModel.GroupRole) list.Add((s, id));
                }
            }
            catch (Exception ex) { Log.Write("bands: the page's bands were not listed: " + ex.Message); }
            return list;
        }

        /// <summary>The band's record, read from any of its shapes, or null.</summary>
        internal static BandRecord RecordOf(Shape picked)
        {
            var strip = StripOf(TopOf(picked));
            return strip == null ? null : BandRecord.Parse(ToolKit.GetTag(strip, BandModel.Tag));
        }

        // ------------------------------------------------------------------ the parts

        private static void Finish(Shape s, int k, string engrave, string role, string id, string name)
        {
            s.Fill.ApplyUniformFill(ToolKit.Shade(k));
            try { s.Outline.SetNoOutline(); } catch (Exception ex) { Log.Write("bands: a band part's outline was not taken off: " + ex.Message); }
            EngravingTypes.Set(s, engrave);
            ToolKit.SetTag(s, BandModel.PartTag, BandModel.PartValue(role, id));
            ToolKit.SetTag(s, Pieces.PieceTag, "0");
            try { s.Name = name; } catch (Exception ex) { Log.Write("bands: a band part was not named: " + ex.Message); }
        }

        /// <summary>The section art (a built-in pattern, or the section frame's art, read once) and the centre piece's art,
        /// and the section frame (to keep aside after the band is made).</summary>
        internal static (BandGeometry.Art Section, BandGeometry.Art Centre, Shape Frame) ArtFor(Document d, Page page, BandRecord rec, List<string> notes)
        {
            page = page ?? d.ActivePage;
            BandGeometry.Art section;
            Shape frame = null;
            if (rec.Pattern.Builtin != null)
            {
                section = BandModel.BuiltinArt(rec.Pattern.Builtin, rec.Height);
                if (section == null) throw new ToolStop("That built-in pattern is not known.");
            }
            else
            {
                frame = BandSection.FindFrame(d, page, rec.Pattern.SectionId);
                if (frame == null) throw new ToolStop("The band's section frame is not in the drawing any more. Design the section again (Design my own section).");
                section = BandSection.Read(frame);
                notes.AddRange(section.Notes);
            }
            BandGeometry.Art centre = null;
            if (rec.Pattern.CentreId != null)
            {
                var cf = BandSection.FindFrame(d, page, rec.Pattern.CentreId);
                if (cf == null) notes.Add("The centre piece's frame is not in the drawing any more: the band was drawn without it.");
                else
                {
                    centre = BandSection.Read(cf);
                    notes.AddRange(centre.Notes);
                    // the centre piece is as tall as the band: its art is stretched across like the section's
                    if (centre.Items.Count == 0) { notes.Add("The centre piece's frame is empty: the band was drawn without it."); centre = null; }
                }
            }
            return (section, centre, frame);
        }

        /// <summary>
        /// One style of the pattern as ONE curve: each layer (pieces that never overlap) is one curve, its fill area and its
        /// stroke (a drawn line as wide as it was drawn, made a shape by CorelDRAW), and the layers are welded together.
        /// Null when the style has nothing that covers any area (open lines with no width). Stops when a weld is refused.
        /// </summary>
        private static Curve StyleCurve(Document d, Layer layer, BandModel.StyleRun run)
        {
            Curve acc = null;
            foreach (var subs in run.Layers)
            {
                Curve c = null;
                if (run.Filled)
                {
                    var closed = subs.Where(x => x.Closed).ToList();
                    if (closed.Count > 0) c = BandGeometry.ToPath(closed).ToCurve(d);
                }
                if (run.Outline > 0)
                {
                    var stroke = Stroke(d, layer, subs, run.Outline);
                    if (stroke != null) c = c == null ? stroke : Union(c, stroke);
                }
                if (c == null || !EmblemClip.HasArea(c)) continue;
                acc = acc == null ? c : Union(acc, c);
            }
            return acc;
        }

        private static Curve Union(Curve a, Curve b)
        {
            var u = EmblemClip.Weld(a, b, cdrWeldMethod.cdrWeldMethodUnion);
            if (u == null) throw new ToolStop("CorelDRAW could not join the band's sections into one pattern. Try a simpler section, or fewer sections.");
            return u;
        }

        // a drawn line as the area it covers: a temporary curve with the line's width, its outline made a shape, read, removed
        private static Curve Stroke(Document d, Layer layer, List<BandGeometry.Sub> subs, double width)
        {
            Shape tmp = null, obj = null;
            try
            {
                tmp = layer.CreateCurve(BandGeometry.ToPath(subs).ToCurve(d));
                tmp.Fill.ApplyNoFill();
                tmp.Outline.SetProperties(width);
                obj = tmp.Outline.ConvertToObject();
                if (obj == null) return null;
                return LinesGeometry.PathOf(obj)?.GetCopy();
            }
            catch (Exception ex)
            {
                Log.Write("bands: a section line was not made a shape: " + ex.Message);
                throw new ToolStop("A line in the section could not be made part of the band. Convert the section's lines to objects (Object > Convert outline to object) and try again.");
            }
            finally
            {
                try { if (obj != null && LinesGeometry.Alive(obj)) obj.Delete(); } catch (Exception ex) { Log.Write("bands: a temporary line shape was not removed: " + ex.Message); }
                try { if (tmp != null && LinesGeometry.Alive(tmp)) tmp.Delete(); } catch (Exception ex) { Log.Write("bands: a temporary line was not removed: " + ex.Message); }
            }
        }

        // the shape itself, or the outermost group it is in
        private static Shape Outermost(Shape s)
        {
            var cur = s;
            for (int guard = 0; cur != null && guard < 64; guard++)
            {
                Shape parent = null;
                try { parent = cur.ParentGroup; } catch (Exception ex) { Log.Write("bands: a shape's group was not read: " + ex.Message); }
                if (parent == null) return cur;
                cur = parent;
            }
            return cur ?? s;
        }

        internal static Page PageOf(Shape s)
        {
            if (s == null) return null;
            try { return s.Page; } catch (Exception ex) { Log.Write("bands: a shape's page was not read: " + ex.Message); return null; }
        }
    }
}
