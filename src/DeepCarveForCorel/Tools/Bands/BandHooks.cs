using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Bands drawn again when the Shape Builder changes the stone they are on (docs\BandBuilder-Plan.md, B5 step 7;
    /// 2026-12-14): "Shape Builder re-place or resize. Hook SbFaces.Rebuild so shapes with DeepCarveSunkBand are rebuilt,
    /// not re-centred. Do the same after ShapeBuilder redraws a part on the main page." A band keeps its record (offset,
    /// height, pattern ...), so it is drawn again on the new outline, never just moved. A band that no longer fits is left
    /// as it was (moved with the design, as before) and said in the notes, so the stone's update itself never stops.
    /// Both run inside the Shape Builder's own undo step.
    /// </summary>
    internal static class BandHooks
    {
        /// <summary>
        /// After SbDraw.Build redrew a stone on its main page: every band on that page built on one of this stone's parts
        /// (its record names the stone; never a linked copy of a face page's band, which names its face page and is copied
        /// again from that page by the face links) whose middle lies on the new stone, drawn again on its part.
        /// </summary>
        internal static void AfterStone(Document d, Page page, string stone, IList<Shape> parts, List<string> notes)
        {
            if (d == null || page == null || string.IsNullOrEmpty(stone) || parts == null || parts.Count == 0) return;
            var boxes = new List<(double L, double B, double R, double T)>();
            foreach (var p in parts)
            {
                try { var b = ShapesDraw.Box(p); boxes.Add((b.X - 1, b.Y - 1, b.X + b.W + 1, b.Y + b.H + 1)); }
                catch (Exception ex) { Log.Write("bands: a new part's box was not read: " + ex.Message); }
            }
            int redrawn = 0;
            foreach (var (top, id) in BandDraw.Tops(page))
            {
                BandRecord rec;
                try { rec = BandDraw.RecordOf(top); }
                catch (Exception ex) { Log.Write("bands: a band's record was not read after the stone was updated: " + ex.Message); continue; }
                if (rec?.Piece == null || rec.Piece.Stone != stone || !string.IsNullOrEmpty(rec.Piece.FaceKey) || rec.Wrap != null) continue;
                try
                {
                    var b = ShapesDraw.Box(BandDraw.StripOf(top) ?? top);
                    double cx = b.X + b.W / 2, cy = b.Y + b.H / 2;
                    if (!boxes.Any(x => cx >= x.L && cx <= x.R && cy >= x.B && cy <= x.T)) continue;   // a band of a copy of the stone
                }
                catch (Exception ex) { Log.Write("bands: a band's box was not read after the stone was updated: " + ex.Message); continue; }
                if (Redraw(d, top, null, notes)) redrawn++;
            }
            if (redrawn > 0) Log.Write("bands: " + redrawn + " band(s) drawn again on the updated stone " + stone);
        }

        /// <summary>
        /// After SbFaces brought one face page up to date (its new face outline is on it): every band on the page is drawn
        /// again on that outline (a band made on the face page, or the linked copy of a band of the stone's main page, which
        /// is on this face). A wrapped band's id goes to <paramref name="wrapped"/>: all its pieces are drawn again once every
        /// face page is up to date (BandWrap.RedrawAll).
        /// </summary>
        internal static void AfterFacePage(Document d, Page page, string faceKey, HashSet<string> wrapped, List<string> notes)
        {
            if (d == null || page == null || string.IsNullOrEmpty(faceKey)) return;
            var tops = BandDraw.Tops(page);
            if (tops.Count == 0) return;
            // the page in front while it is measured and drawn on (CorelDRAW measures from the page in front); the page that
            // was in front comes back
            Page back = null;
            try { back = d.ActivePage; } catch (Exception ex) { Log.Write("bands: the page in front was not read: " + ex.Message); }
            try
            {
                try { page.Activate(); } catch (Exception ex) { Log.Write("bands: a face page was not put in front: " + ex.Message); }
                var piece = BandKeys.Find(page, new BandRecord.PieceRef { FaceKey = faceKey }, null);
                if (piece == null) { Log.Write("bands: face page " + faceKey + " has no face outline; its bands were left as they are"); return; }
                int redrawn = 0;
                foreach (var (top, id) in tops)
                {
                    BandRecord rec;
                    try { rec = BandDraw.RecordOf(top); }
                    catch (Exception ex) { Log.Write("bands: a band's record was not read after its face page was updated: " + ex.Message); continue; }
                    if (rec == null) continue;
                    if (rec.Wrap != null) { wrapped?.Add(rec.Id); continue; }
                    if (Redraw(d, top, piece, notes)) redrawn++;
                }
                if (redrawn > 0) Log.Write("bands: " + redrawn + " band(s) drawn again on the updated face page " + faceKey);
            }
            finally
            {
                if (back != null) { try { back.Activate(); } catch (Exception ex) { Log.Write("bands: the page in front was not put back: " + ex.Message); } }
            }
        }

        // one band drawn again; a band that cannot be is left and said
        private static bool Redraw(Document d, Shape top, BandKeys.Piece on, List<string> notes)
        {
            try { BandDraw.Rebuild(d, top, null, on); return true; }
            catch (ToolStop ex)
            {
                notes?.Add("A band could not be drawn again on the new stone, so it was left as it was: " + ex.Message);
                Log.Write("bands: a band was not drawn again after the stone changed: " + ex.Message);
            }
            catch (Exception ex)
            {
                notes?.Add("A band could not be drawn again on the new stone, so it was left as it was.");
                Log.Write("bands: a band was not drawn again after the stone changed: " + ex);
            }
            return false;
        }
    }
}
