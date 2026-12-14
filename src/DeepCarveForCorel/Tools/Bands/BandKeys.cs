using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Which stone piece a band belongs to (docs\BandBuilder-Plan.md, B2 "Finding the piece"; 2026-12-14). The Shape
    /// Builder's piece key <c>stone + "|" + piece</c> lives here now (moved from ShapesBand, where it was written out in
    /// line; PaintPacket.PieceKeyOf calls it). A band's record keeps the piece as <see cref="BandRecord.PieceRef"/>: the
    /// stone, piece and part ids from the part's DeepCarveShape tag, or the face key of a face page's outline. A band on a
    /// plain drawn stone keeps no key: it is found again as the stone its strip sits on.
    /// </summary>
    internal static class BandKeys
    {
        /// <summary>
        /// The Shape Builder's key for the one stone piece a part belongs to: <c>stone + "|" + piece</c>, the piece id,
        /// else the part id before "-" (a wing "p2-wingL" belongs to "p2"), else "main" (a single stone's one piece, as the
        /// quote names it: SbArt.PartIds). Null for no tag, no stone, a preview or an end view. Pure.
        /// </summary>
        internal static string PieceKeyOf(JObject tag)
        {
            if (tag == null) return null;
            try
            {
                var stone = ((string)tag["stone"] ?? "").Trim();
                if (stone.Length == 0) return null;
                if ((bool?)tag["preview"] ?? false) return null;
                if ((string)tag["view"] == "end") return null;
                var piece = ((string)tag["pieceId"] ?? "").Trim();
                if (piece.Length == 0) piece = (((string)tag["partId"] ?? "").Split('-')[0]).Trim();
                if (piece.Length == 0) piece = "main";
                return stone + "|" + piece;
            }
            catch { return null; }
        }

        /// <summary>The piece reference of a part's DeepCarveShape tag (pure), or null when it is not a Shape Builder part.</summary>
        internal static BandRecord.PieceRef RefOf(JObject tag)
        {
            var key = PieceKeyOf(tag);
            if (key == null) return null;
            int bar = key.IndexOf('|');
            return new BandRecord.PieceRef
            {
                Stone = key.Substring(0, bar),
                PieceId = key.Substring(bar + 1),
                PartId = ((string)tag["partId"] ?? (string)tag["part"] ?? "").Trim()
            };
        }

        // ------------------------------------------------------------------ CorelDRAW: the piece of a shape

        /// <summary>A piece the band goes on: its outline as a line (inches), the shape it was read from and its reference.</summary>
        internal sealed class Piece
        {
            public ShapesLine Line;
            public Shape Source;
            public BandRecord.PieceRef Ref;
        }

        /// <summary>
        /// The piece a picked shape is (call inside ToolKit.Run or Look): a face page's outline, a Shape Builder part, or a
        /// plain closed shape. A group holding one Shape Builder piece gives that piece's largest closed outline (a piece's
        /// wings are parts of it); a group holding more than one piece stops with a plain message (owner, 2026-12-08: the
        /// largest would quietly be the tablet). Null when the shape has no closed outline.
        /// </summary>
        internal static Piece Of(Shape picked)
        {
            if (picked == null || IsBandOrFrame(picked) || OnPreviewLayer(picked)) return null;
            var own = ShapesLine.FromShape(picked);
            if (own != null && own.Closed) return new Piece { Line = own, Source = picked, Ref = RefOfShape(picked) };
            if (!ToolKit.IsGroup(picked)) return null;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var leaf in ToolKit.Leaves(picked))
            {
                var key = PieceKeyOf(Json(leaf, ShapesBuilder.Tag));
                if (key != null) keys.Add(key);
            }
            if (keys.Count > 1)
                throw new ToolStop("The shape picked holds " + keys.Count + " pieces of the stone. Pick the one piece the band goes on: hold Ctrl and click it inside the stone.");
            Piece best = null; double area = 0;
            foreach (var leaf in ToolKit.Leaves(picked))
            {
                if (IsBandOrFrame(leaf)) continue;
                var tag = Json(leaf, ShapesBuilder.Tag);
                if (tag != null && (string)tag["view"] == "end") continue;   // an end view is a picture of a part, not the piece
                var l = ShapesLine.FromShape(leaf);
                if (l == null || !l.Closed) continue;
                double a = Math.Abs(l.SignedArea);
                if (a > area) { area = a; best = new Piece { Line = l, Source = leaf, Ref = RefOfShape(leaf) }; }
            }
            return best;
        }

        /// <summary>The reference of one shape: its face key (a face page's outline), or its Shape Builder tag, or null.</summary>
        internal static BandRecord.PieceRef RefOfShape(Shape s)
        {
            try
            {
                if (ToolKit.GetTag(s, SbLinks.OutlineTag) != null)
                {
                    var face = ToolKit.GetTag(s, SbFaces.Tag);
                    if (!string.IsNullOrEmpty(face)) return new BandRecord.PieceRef { FaceKey = face };
                }
            }
            catch (Exception ex) { Log.Write("bands: a face outline's key was not read: " + ex.Message); }
            return RefOf(Json(s, ShapesBuilder.Tag));
        }

        /// <summary>
        /// The piece a band's record names, on <paramref name="page"/> (call inside ToolKit.Run or Look): the face outline
        /// with its face key, else the Shape Builder part with its piece key (the same part id first, then the piece's
        /// largest outline), else (plan B2 fallback, and for a plain drawn stone) the smallest closed shape round the point
        /// <paramref name="near"/> (the old strip's middle) that is not a band, a section or a lettering or panel shape.
        /// Null when none is found.
        /// </summary>
        internal static Piece Find(Page page, BandRecord.PieceRef want, (double X, double Y)? near)
        {
            if (page == null) return null;
            var all = new List<Shape>();
            try { foreach (Shape s in page.Shapes.FindShapes()) all.Add(s); }
            catch (Exception ex) { Log.Write("bands: the page's shapes were not listed: " + ex.Message); return null; }
            all.RemoveAll(OnPreviewLayer);   // Show on drawing's preview is never the stone (band builder review, 2026-12-14)
            if (want != null && !string.IsNullOrEmpty(want.FaceKey))
            {
                var faces = new List<Piece>();
                foreach (var s in all)
                {
                    if (ToolKit.IsGroup(s) || ToolKit.GetTag(s, SbLinks.OutlineTag) == null || ToolKit.GetTag(s, SbFaces.Tag) != want.FaceKey) continue;
                    var l = ShapesLine.FromShape(s);
                    if (l != null && l.Closed) faces.Add(new Piece { Line = l, Source = s, Ref = want });
                }
                if (faces.Count > 0) return faces.FirstOrDefault(p => Holds(p, near)) ?? faces[0];
            }
            if (want != null && !string.IsNullOrEmpty(want.Stone))
            {
                string key = want.Stone + "|" + want.PieceId;
                // band builder review, 2026-12-14: copies of a Shape Builder stone on one page share its stone id (SbDraw.OldParts
                // asks which copy to change), so the part round `near` (the old strip's middle) comes first: else a band was
                // redrawn on the other copy. Only when none holds it: the same part id, then the piece's largest outline.
                Piece same = null, best = null, sameRound = null, bestRound = null; double area = 0, areaRound = 0;
                foreach (var s in all)
                {
                    if (ToolKit.IsGroup(s) || IsBandOrFrame(s)) continue;
                    var tag = Json(s, ShapesBuilder.Tag);
                    if (PieceKeyOf(tag) != key) continue;
                    var l = ShapesLine.FromShape(s);
                    if (l == null || !l.Closed) continue;
                    var p = new Piece { Line = l, Source = s, Ref = RefOf(tag) };
                    bool samePart = !string.IsNullOrEmpty(want.PartId) && p.Ref.PartId == want.PartId;
                    double a = Math.Abs(l.SignedArea);
                    if (Holds(p, near))
                    {
                        if (sameRound == null && samePart) sameRound = p;
                        if (a > areaRound) { areaRound = a; bestRound = p; }
                    }
                    if (same == null && samePart) same = p;
                    if (a > area) { area = a; best = p; }
                }
                var found = sameRound ?? bestRound ?? same ?? best;
                if (found != null) return found;
            }
            if (near == null) return null;
            Piece round = null; double least = double.MaxValue;
            foreach (var s in all)
            {
                if (ToolKit.IsGroup(s) || IsBandOrFrame(s) || ToolKit.IsText(s)) continue;
                if (!string.IsNullOrEmpty(ToolKit.GetTag(s, EngravingTypes.Tag)) || ToolKit.GetTag(s, PanelsBuilder.Tag) != null) continue;
                double boxArea;
                try
                {
                    var b = ShapesDraw.Box(s);
                    if (near.Value.X < b.X || near.Value.X > b.X + b.W || near.Value.Y < b.Y || near.Value.Y > b.Y + b.H) continue;
                    boxArea = b.W * b.H;
                    if (boxArea >= least) continue;
                }
                catch (Exception ex) { Log.Write("bands: a shape's box was not read: " + ex.Message); continue; }
                var l = ShapesLine.FromShape(s);
                if (l == null || !l.Closed || !BandGeometry.Inside(near.Value, l.P)) continue;
                least = boxArea;
                round = new Piece { Line = l, Source = s, Ref = RefOfShape(s) };
            }
            return round;
        }

        // the piece's outline holds the point (no point: never)
        private static bool Holds(Piece p, (double X, double Y)? near) =>
            near != null && p?.Line != null && BandGeometry.Inside(near.Value, p.Line.P);

        /// <summary>True for a shape on the "DeepCarve preview (temporary)" layer (the Band window's Show on drawing): never
        /// a piece and never a band's art (band builder review, 2026-12-14).</summary>
        internal static bool OnPreviewLayer(Shape s)
        {
            try { return s != null && ShapesPreview.IsPreviewLayer(s.Layer); }
            catch (Exception ex) { Log.Write("bands: a shape's layer was not read: " + ex.Message); return false; }
        }

        /// <summary>True for a band's own shapes (new or old) and band section frames: never a piece.</summary>
        internal static bool IsBandOrFrame(Shape s) =>
            ToolKit.GetTag(s, BandModel.Tag) != null || ToolKit.GetTag(s, BandModel.PartTag) != null
            || ToolKit.GetTag(s, BandSection.Tag) != null
            || ToolKit.GetTag(s, ShapesBand.BandTag) != null || ToolKit.GetTag(s, ShapesBand.BoxTag) != null;

        private static JObject Json(Shape s, string tag)
        {
            var t = ToolKit.GetTag(s, tag);
            if (string.IsNullOrEmpty(t) || !t.TrimStart().StartsWith("{")) return null;
            try { return JObject.Parse(t); }
            catch (Exception ex) { Log.Write("bands: a " + tag + " tag was not read: " + ex.Message); return null; }
        }
    }
}
