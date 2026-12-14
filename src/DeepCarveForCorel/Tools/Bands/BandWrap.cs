using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// End bands that wrap onto the front and back (docs\BandBuilder-Plan.md, B5 step 8; 2026-12-14): the CorelDRAW side.
    /// Owner, 2026-12-14: "Part way" keeps a distance onto the front and onto the back; "All the way" is "a closed ring round
    /// the tablet". The band is designed once, on the tablet's end face page, and laid out round the stone in pure C#
    /// (<see cref="BandRing.Lay"/>); here the stone's face pages are found by their keys (&lt;part&gt;.front, .right, .back,
    /// .left and the upright edge strips between them, all of the same stone), each piece is drawn on its own page and cut to
    /// that face's outline (<see cref="BandDraw.DrawOn"/>), and every piece carries the same record (the same id, the same
    /// wrap) and the page borders it carries on across, for the 3D proof (plan B5 step 9).
    /// All the pieces are one band: changing it on any of its pages draws every piece again (<see cref="Redraw"/>), and so
    /// does the Shape Builder when it brings the face pages up to date (<see cref="RedrawAll"/>, SbFaces), so the band is
    /// redrawn to fit, never just moved. A face the band would go on that has no page is not made here (its drawing comes
    /// from the Shape Builder): the band stops and says to import it. A Rock Pitch face stops it too (plan part A: "make the
    /// ends polished or sawn first in the Shape Builder").
    /// Pages are put in front while they are read and drawn on (CorelDRAW measures a page that is not in front from the one
    /// that is, SbFaces.Rebuild), and the page that was in front comes back.
    /// </summary>
    internal static class BandWrap
    {
        // ------------------------------------------------------------------ the face pages

        /// <summary>The face page key of a page (its mark's "key"), or null for a page that is not a face page.</summary>
        internal static string KeyOf(Page p)
        {
            try { return (string)SbLinks.Mark(p)?["key"]; }
            catch (Exception ex) { Log.Write("bands: a page's face mark was not read: " + ex.Message); return null; }
        }

        /// <summary>The stone a face page belongs to (its mark's "stone"; null for a page not linked with a stone yet).</summary>
        internal static string StoneOf(Page p)
        {
            try { return (string)SbLinks.Mark(p)?["stone"]; }
            catch (Exception ex) { Log.Write("bands: a page's face mark was not read: " + ex.Message); return null; }
        }

        /// <summary>The face pages of one stone, by key (the later page when two share a key, as SbFaces keeps them).</summary>
        internal static Dictionary<string, Page> FacePages(Document d, string stone)
        {
            var map = new Dictionary<string, Page>(StringComparer.Ordinal);
            foreach (Page p in d.Pages)
            {
                JObject m;
                try { m = SbLinks.Mark(p); } catch (Exception ex) { Log.Write("bands: a page's face mark was not read: " + ex.Message); continue; }
                if (m == null || (bool?)m["unlinked"] == true || !string.Equals((string)m["stone"], stone, StringComparison.Ordinal)) continue;
                var key = (string)m["key"];
                if (!string.IsNullOrEmpty(key)) map[key] = p;
            }
            return map;
        }

        /// <summary>The face pages round the end, read: the pure input of <see cref="BandRing.Lay"/> and the pages by key.</summary>
        internal sealed class Ring
        {
            public string Stone;
            public BandRing.Input Input;
            public readonly Dictionary<string, Page> Pages = new Dictionary<string, Page>(StringComparer.Ordinal);
        }

        /// <summary>
        /// Reads the face pages of the part whose end is <paramref name="endKey"/>, on the stone <paramref name="stone"/>:
        /// each one's face outline (put in its face's frame: x from its left edge, y up from its bottom), its size and whether
        /// it is Rock Pitch (its mark's finish). Each page is put in front while it is read; the page in front comes back.
        /// Null when the end's own page is not found.
        /// </summary>
        internal static Ring Read(Document d, string stone, string endKey)
        {
            var part = BandRing.Split(endKey).Part;
            if (part == null) return null;
            var pages = FacePages(d, stone);
            if (!pages.ContainsKey(endKey)) return null;
            var ring = new Ring { Stone = stone, Input = new BandRing.Input { EndKey = endKey } };
            Page back = null;
            try { back = d.ActivePage; } catch (Exception ex) { Log.Write("bands: the page in front was not read: " + ex.Message); }
            // band builder review, 2026-12-14: the Band window's preview reads the ring outside ToolKit.Run, where CorelDRAW's
            // events are on, and the face links (SbLinks.OnPage) took each page put in front as the designer switching pages
            // (the wrong page won a link, and a "Link face designs" step was made). The pages are put in front quietly: the
            // events off and the face links held (SbLinks.Busy), both put back as they were.
            var app = ToolKit.App;
            bool wasBusy = SbLinks.Busy, eventsOff = false;
            try { if (app != null && app.EventsEnabled) { app.EventsEnabled = false; eventsOff = true; } }
            catch (Exception ex) { Log.Write("bands: CorelDRAW's events were not turned off while the face pages were read: " + ex.Message); }
            SbLinks.Busy = true;
            try
            {
                foreach (var kv in pages)
                {
                    var key = kv.Key;
                    if (BandRing.Split(key).Part != part) continue;
                    var local = BandRing.Split(key).Local;
                    if (!BandRing.Sides.Contains(local) && !local.StartsWith("e_", StringComparison.Ordinal)) continue;
                    var page = kv.Value;
                    InFront(page);
                    var piece = BandKeys.Find(page, new BandRecord.PieceRef { FaceKey = key }, null);
                    if (piece?.Line == null) { Log.Write("bands: the face page " + key + " has no face outline; left out of the ring"); continue; }
                    var (l, b, r, t) = piece.Line.Box();
                    if (!(r - l > 1e-3) || !(t - b > 1e-3)) { Log.Write("bands: the face page " + key + " measured " + (r - l) + " x " + (t - b) + "; left out of the ring"); continue; }
                    JObject mark = null;
                    try { mark = SbLinks.Mark(page); } catch (Exception ex) { Log.Write("bands: a page's face mark was not read: " + ex.Message); }
                    bool rock = false;
                    try { rock = SbDraw.MapFinish((string)mark?["finish"], (string)mark?["look"]) == GraniteFinish.Pitched; }
                    catch (Exception ex) { Log.Write("bands: the finish of face page " + key + " was not read: " + ex.Message); }
                    ring.Input.Faces.Add(new BandRing.Face
                    {
                        Key = key, W = r - l, H = t - b, Rock = rock,
                        Outline = new ShapesLine(piece.Line.P.Select(q => (q.X - l, q.Y - b)), true)
                    });
                    ring.Pages[key] = page;
                }
            }
            finally
            {
                InFront(back);
                SbLinks.Busy = wasBusy;
                if (eventsOff) { try { app.EventsEnabled = true; } catch (Exception ex) { Log.Write("bands: CorelDRAW's events were not turned back on: " + ex.Message); } }
            }
            return ring;
        }

        /// <summary>
        /// Plain words when <paramref name="page"/> is a face page whose face is Rock Pitch (its mark's finish), else null:
        /// a band is never blasted on to it (plan part A, end bands item 5: "If the ends are Rock Pitch, the tool says so";
        /// band builder review, 2026-12-14: a band kept on the end face only was drawn on a pitched end with no word).
        /// </summary>
        internal static string RockWords(Page page)
        {
            if (page == null) return null;
            try
            {
                var mark = SbLinks.Mark(page);
                if (mark == null) return null;
                if (SbDraw.MapFinish((string)mark["finish"], (string)mark["look"]) != GraniteFinish.Pitched) return null;
                var key = (string)mark["key"];
                bool end = BandRing.IsEnd(key);
                return "The " + BandRing.FaceName(key) + " is Rock Pitch, so a band cannot be blasted on to it. Make "
                    + (end ? "the ends" : "it") + " polished or sawn first in the Shape Builder, then build the band.";
            }
            catch (Exception ex) { Log.Write("bands: the face page's finish was not read: " + ex.Message); return null; }
        }

        private static void InFront(Page p)
        {
            if (p == null) return;
            try { p.Activate(); } catch (Exception ex) { Log.Write("bands: a page was not put in front: " + ex.Message); }
        }

        /// <summary>
        /// The pieces that make up ONE wrapped band with this id: one per face page. Band builder review, 2026-12-14: a
        /// copy pasted from a piece keeps its id, and changing the band deleted the copy with the old pieces (help,
        /// stone-pieces.md item 9: "a copy pasted from it is never touched"). On the page of <paramref name="keep"/> (the
        /// piece picked) that piece; on another page with more than one, the one lowest in the stacking order (a pasted copy
        /// goes on top of it). <paramref name="shared"/>: some other shape has the id too, so the band drawn again takes a
        /// new id (as BandDraw.Rebuild does for a plain band) and the copies are left as they are.
        /// </summary>
        internal static List<Shape> OnePerPage(Document d, string stone, string id, Shape keep, out bool shared)
        {
            var list = new List<Shape>();
            shared = false;
            if (string.IsNullOrEmpty(id)) return list;
            foreach (var p in FacePages(d, stone).Values)
            {
                var here = BandDraw.Tops(p).Where(t => t.Id == id).Select(t => t.Top).ToList();   // top of the stacking order first
                if (here.Count == 0) continue;
                if (here.Count > 1) shared = true;
                var mine = keep != null ? here.FirstOrDefault(s => SameShape(s, keep)) : null;
                list.Add(mine ?? here[here.Count - 1]);
            }
            return list;
        }

        // ------------------------------------------------------------------ drawing

        /// <summary>
        /// Draws a wrapped band on every face page it goes on (call inside ToolKit.Run: one undo step), the shapes of
        /// <paramref name="old"/> (its pieces drawn before) removed once the new ones are all made; when one piece cannot be
        /// drawn, nothing new is left and the old pieces stay. <paramref name="stone"/>: the stone of the face pages.
        /// Gives back the end page's piece (the master copy) with the summary and notes.
        /// </summary>
        internal static BandDraw.Made Build(Document d, string stone, BandRecord rec, IList<Shape> old)
        {
            if (rec?.Wrap == null) throw new ToolStop("The band does not wrap.");
            if (string.IsNullOrEmpty(stone)) throw new ToolStop("The end face page is not linked with a Shape Builder stone, so the front and back pages cannot be found. Bring the face pages up to date from the Shape Builder.");
            var why = rec.Refusal();
            if (why != null) throw new ToolStop(why);
            Page back = null;
            try { back = d.ActivePage; } catch (Exception ex) { Log.Write("bands: the page in front was not read: " + ex.Message); }
            try
            {
                var ring = Read(d, stone, rec.Wrap.EndKey);
                if (ring == null || !ring.Pages.TryGetValue(rec.Wrap.EndKey, out var endPage))
                    throw new ToolStop("The end face page the band is made from is not in this drawing any more, or has no face outline. Import the tablet's faces from the Shape Builder first.");
                var notes = new List<string>();
                BandGeometry.Art art = null, centre = null;
                Shape frame = null;
                if (rec.Patterned) (art, centre, frame) = BandDraw.ArtFor(d, endPage, rec, notes);
                var lay = BandRing.Lay(ring.Input, rec, art, centre);
                if (lay.Refusal != null) throw new ToolStop(lay.Refusal);
                notes.AddRange(lay.Notes);
                if (string.IsNullOrEmpty(rec.Id)) rec.Id = BandRecord.NewId();
                // owner, 2026-12-14 (answer 6): priced by its running length, the whole run on every piece (the quote counts it once)
                rec.Length = Math.Round(lay.Length, 3);

                var made = new List<BandDraw.Made>();
                BandDraw.Made master = null;
                try
                {
                    foreach (var pl in lay.Parts)
                    {
                        var page = ring.Pages[pl.Part.Key];
                        InFront(page);
                        var piece = BandKeys.Find(page, new BandRecord.PieceRef { FaceKey = pl.Part.Key }, null);
                        if (piece == null) throw new ToolStop("The face outline of the " + pl.Part.Role + " page was not found. Bring the face pages up to date from the Shape Builder, then build the band again.");
                        // the face's frame to its page, measured now the page is in front
                        var (l, b, _, _) = piece.Line.Box();
                        var poly = pl.Strip.Select(q => (q.X + l, q.Y + b)).ToList();
                        var runs = pl.Runs.Select(r => new BandDraw.PatternRun
                        {
                            Style = BandRing.Moved(r.Style, l, b),
                            Clip = r.Clip == null ? ((double, double)?)null : (r.Clip.Value.X0 + l, r.Clip.Value.X1 + l)
                        }).ToList();
                        var pr = BandRing.RecordFor(rec, pl.Part);
                        // its own share of the run and how many pieces the band has (a copy of only some is priced by these)
                        pr.PieceLength = Math.Round(pl.Length, 3);
                        pr.Pieces = lay.Parts.Count;
                        var m = BandDraw.DrawOn(d, piece, pr, poly, runs, lay.Summary);
                        made.Add(m);
                        if (pl.Part.Role == "end") master = m;
                        // the new piece where an old one on this page was in the stacking order
                        var was = old?.FirstOrDefault(o => SamePage(o, page));
                        if (was != null) { try { m.Top.OrderFrontOf(was); } catch (Exception ex) { Log.Write("bands: a wrapped band's piece was not put where the old one was: " + ex.Message); } }
                    }
                }
                catch
                {
                    foreach (var m in made) { try { m.Top?.Delete(); } catch (Exception ex) { Log.Write("bands: a half-made wrapped band piece was not removed: " + ex.Message); } }
                    throw;
                }
                foreach (var o in old ?? new List<Shape>())
                {
                    try { if (LinesGeometry.Alive(o)) o.Delete(); }
                    catch (Exception ex) { Log.Write("bands: an old piece of a wrapped band was not removed: " + ex.Message); }
                }
                BandDraw.KeepFrames(d, endPage, rec, frame, notes);
                master = master ?? made.FirstOrDefault();
                master.Notes.AddRange(notes);
                Log.Write("bands: wrapped band " + rec.Id + " drawn on " + made.Count + " face pages (" + lay.Summary + ")");
                return master;
            }
            finally { InFront(back); }
        }

        /// <summary>
        /// A wrapped band drawn again (BandDraw.Rebuild sends it here; plan B5 step 8: "Changing it on any of those pages
        /// redraws all of them"): <paramref name="top"/> is the piece picked, <paramref name="was"/> its record and
        /// <paramref name="rec"/> the band's new one (the same id). Still wrapped: every piece is drawn again from the end
        /// page. No longer wrapped: the band is drawn on its end page only and its other pieces are removed. Newly wrapped
        /// (a band on an end page): drawn round the stone in its place.
        /// </summary>
        internal static BandDraw.Made Redraw(Document d, Shape top, BandRecord was, BandRecord rec)
        {
            var page = BandDraw.PageOf(top) ?? d.ActivePage;
            var stone = StoneOf(page);
            if (KeyOf(page) == null) throw new ToolStop("A band that wraps round the stone is made on the tablet's end face page. Open the end's face page from the Shape Builder.");
            // only the pieces of this one band: a pasted copy that shares the id is left, and the band takes a new id
            bool shared = false;
            var old = was?.Wrap != null ? OnePerPage(d, stone, rec.Id, top, out shared) : new List<Shape>();
            if (was?.Wrap == null) shared = BandDraw.Tops(page).Count(t => t.Id == rec.Id) > 1;
            if (!old.Any(o => SameShape(o, top))) old.Add(top);
            if (shared)
            {
                rec.Id = BandRecord.NewId();
                Log.Write("bands: a pasted copy shared a wrapped band's id; the band drawn again now has the new id " + rec.Id);
            }
            if (rec.Wrap != null)
            {
                if (was?.Wrap == null && rec.Wrap.EndKey != KeyOf(page)) throw new ToolStop("Wrap a band from the tablet's end face page.");
                return Build(d, stone, rec, old);
            }
            // no longer wrapped: on its end page only
            var endKey = was.Wrap.EndKey;
            var endPage = FacePages(d, stone).TryGetValue(endKey, out var ep) ? ep : page;
            Page back = null;
            try { back = d.ActivePage; } catch (Exception ex) { Log.Write("bands: the page in front was not read: " + ex.Message); }
            try
            {
                InFront(endPage);
                var piece = BandKeys.Find(endPage, new BandRecord.PieceRef { FaceKey = endKey }, null);
                if (piece == null) throw new ToolStop("The end face page the band was made from is not in this drawing any more.");
                rec.Piece = piece.Ref;
                rec.Part = "main";
                rec.Open = null;
                rec.PieceLength = 0; rec.Pieces = 0;
                var made = BandDraw.Draw(d, piece, rec);
                var there = old.FirstOrDefault(o => SamePage(o, endPage));
                if (there != null) { try { made.Top.OrderFrontOf(there); } catch (Exception ex) { Log.Write("bands: the band was not put where its old piece was: " + ex.Message); } }
                foreach (var o in old) { try { if (LinesGeometry.Alive(o)) o.Delete(); } catch (Exception ex) { Log.Write("bands: an old piece of a wrapped band was not removed: " + ex.Message); } }
                return made;
            }
            finally { InFront(back); }
        }

        /// <summary>
        /// The Shape Builder brought face pages up to date (SbFaces; plan B5 step 7: "If the stone's length or thickness
        /// changes in the Shape Builder, the band is redrawn to fit, not just moved"): each wrapped band with one of these
        /// ids is drawn again round the stone from its own record (the end page's piece first). A band that no longer fits
        /// is left as it was and said in <paramref name="notes"/>. Inside the caller's undo step.
        /// </summary>
        internal static void RedrawAll(Document d, string stone, IEnumerable<string> ids, List<string> notes)
        {
            foreach (var id in (ids ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrEmpty(x)).Distinct())
            {
                try
                {
                    // one piece per face page (a pasted copy with the same id is left; the band then takes a new id)
                    var pieces = OnePerPage(d, stone, id, null, out var shared);
                    var recs = pieces.Select(p => (Top: p, Rec: BandDraw.RecordOf(p))).Where(x => x.Rec?.Wrap != null).ToList();
                    if (recs.Count == 0) continue;
                    var master = recs.FirstOrDefault(x => x.Rec.Part == "end");
                    var rec = (master.Rec ?? recs[0].Rec).Clone();
                    rec.Id = shared ? BandRecord.NewId() : id;
                    Build(d, stone, rec, pieces);
                }
                catch (ToolStop ex)
                {
                    notes?.Add("A band that wraps round the stone was left as it was: " + ex.Message);
                    Log.Write("bands: wrapped band " + id + " not redrawn after the face pages were updated: " + ex.Message);
                }
                catch (Exception ex)
                {
                    notes?.Add("A band that wraps round the stone could not be redrawn; it was left as it was.");
                    Log.Write("bands: wrapped band " + id + " not redrawn after the face pages were updated: " + ex);
                }
            }
        }

        // ------------------------------------------------------------------ the window's preview on the drawing

        /// <summary>
        /// Show on drawing for a wrapped band: a temporary preview on each face page it goes on (the "DeepCarve preview
        /// (temporary)" layer: never printed or plotted, removed before saving): the strip cut to the face and the pattern's
        /// filled shapes in their finish's grey. Inside ToolKit.Run.
        /// </summary>
        internal static void Show(Document d, Ring ring, BandRing.Layout lay, bool raised)
        {
            if (ring == null || lay == null || lay.Refusal != null) return;
            Page back = null;
            try { back = d.ActivePage; } catch (Exception ex) { Log.Write("bands: the page in front was not read: " + ex.Message); }
            try
            {
                int k = BandModel.PatternFinish(raised).K;
                foreach (var pl in lay.Parts)
                {
                    if (!ring.Pages.TryGetValue(pl.Part.Key, out var page)) continue;
                    InFront(page);
                    var piece = BandKeys.Find(page, new BandRecord.PieceRef { FaceKey = pl.Part.Key }, null);
                    var outline = piece == null ? null : LinesGeometry.PathOf(piece.Source);
                    if (outline == null) continue;
                    var (l, b, _, _) = piece.Line.Box();
                    var layer = ShapesPreview.LayerOn(page);
                    var cut = EmblemClip.Weld(BandGeometry.PolygonPath(pl.Strip, l, b).ToCurve(d), outline, cdrWeldMethod.cdrWeldMethodIntersect);
                    if (cut == null || !EmblemClip.HasArea(cut)) continue;
                    var shown = new List<Shape>();
                    var strip = layer.CreateCurve(cut.GetCopy());
                    strip.Fill.ApplyUniformFill(ToolKit.Shade(BandModel.StripFinish().K));
                    strip.Outline.SetNoOutline();
                    shown.Add(strip);
                    foreach (var run in pl.Runs)
                    {
                        if (!run.Style.Filled) continue;
                        foreach (var subs in run.Style.Layers)
                        {
                            var closed = subs.Where(x => x.Closed).ToList();
                            if (closed.Count == 0) continue;
                            var inBand = EmblemClip.Weld(BandGeometry.ToPath(closed, l, b).ToCurve(d), cut, cdrWeldMethod.cdrWeldMethodIntersect);
                            if (inBand == null || !EmblemClip.HasArea(inBand)) continue;
                            var p = layer.CreateCurve(inBand);
                            p.Fill.ApplyUniformFill(ToolKit.Shade(k));
                            p.Outline.SetNoOutline();
                            shown.Add(p);
                        }
                    }
                    var g = ShapesDraw.Group(shown, "Band preview (temporary)");
                    ShapesPreview.Mark(g);
                }
            }
            finally { InFront(back); }
        }

        // ------------------------------------------------------------------ helpers

        private static bool SamePage(Shape s, Page p)
        {
            try { return s != null && p != null && s.Page.Index == p.Index; }
            catch (Exception ex) { Log.Write("bands: a shape's page was not read: " + ex.Message); return false; }
        }

        private static bool SameShape(Shape a, Shape b)
        {
            try { return a != null && b != null && a.StaticID == b.StaticID && a.Page.Index == b.Page.Index; }
            catch { return false; }
        }
    }
}
