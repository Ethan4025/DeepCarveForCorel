using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    // FillsGranite, part: putting granite on: Apply, the finish picker, granite clicks, pictures and tiles.
    internal static partial class FillsGranite
    {
        // ------------------------------------------------------------------ putting granite on

        /// <summary>Puts this granite on every granite shape among <paramref name="parts"/> (new tiles at the granite's own size).</summary>
        public static FillsResult Apply(IEnumerable<Shape> parts, Granite g)
        {
            return Each(parts, "granite", (s, r) =>
            {
                if (!CanFill(s) || !OnUsableLayer(s)) return;
                var old = ReadTag(s);
                var f = FinishOf(s, old);
                if (f == null) { r.Skipped++; return; }
                if (!FillsFinish.IsPlain(f.Value) && !HasGraniteLetters(s, f.Value)) { r.Skipped++; return; }   // a text whose letters all have their own color
                var tag = new GraniteTag { Key = g.Key, Name = g.Name, Finish = f.Value.ToString(), K = FillsFinish.K(f.Value) };
                // grayed lettering keeps the paint (or an old drawing's stain colour) it remembers, so it comes back
                if (FillsFinish.IsPlain(f.Value) && old != null && old.FinishValue == f) { tag.Paint = old.Paint; tag.Stain = old.Stain; }
                if (!Put(s, g, f.Value, tag, null)) { r.Miss("No " + FillsFinish.Words(f.Value) + " finish for " + g.Name); return; }
                WriteTag(s, tag);
                r.Done++;
            });
        }

        /// <summary>No granite picked in the Granite tab yet (the finish picker's note).</summary>
        public const string NoGranitePicked = "No granite picked yet";

        /// <summary>
        /// The parts the finish picker works on: every fillable part of the unlocked selected shapes (also inside groups and
        /// PowerClips), not on a "Notes" layer, not a bitmap, not a shape with no fill (an outline-only border, frame or
        /// cut line keeps showing what is behind it), not the hidden original words of an outline letter. Locked shapes (or shapes on a locked layer, or locked shapes
        /// inside a group) are counted in <paramref name="locked"/> and left out.
        /// </summary>
        public static List<Shape> PickerParts(IEnumerable<Shape> top, out int locked)
        {
            locked = 0;
            var list = new List<Shape>();
            foreach (var t in top)
            {
                if (!FillsSpecial.Editable(t)) { locked++; continue; }
                foreach (var s in Parts(new[] { t }))
                {
                    if (!CanFill(s) || !OnUsableLayer(s) || FillsSpecial.IsBitmap(s) || NoFill(s)) continue;
                    if (EngravingTypes.PartOf(s) == "letters") continue;          // hidden words of an outline letter
                    if (ToolKit.IsLocked(s)) { locked++; continue; }
                    list.Add(s);
                }
            }
            return list;
        }

        // a shape (not a text with letters of several fills) with no fill at all
        private static bool NoFill(Shape s)
        {
            try { return MixedRuns(s) == null && s.Fill.Type == cdrFillType.cdrNoFill; } catch { return false; }
        }

        /// <summary>
        /// True when the shape shows black cut lettering, Lettering (cut) K100: a CMYK fill of C0 M0 Y0 K100 (its fill, or any
        /// run of a text's letters). Black put on another way (RGB 0,0,0, gray or black-and-white black, rich black) is
        /// artwork, not cut lettering.
        /// </summary>
        public static bool ShowsCut(Shape s)
        {
            var runs = MixedRuns(s);
            if (runs == null) { try { return IsCutFill(s.Fill); } catch { return false; } }
            foreach (var r in runs) { try { if (IsCutFill(r.Fill)) return true; } catch { } }
            return false;
        }

        private static bool IsCutFill(Fill fill)
        {
            try
            {
                if (fill.Type != cdrFillType.cdrUniformFill) return false;
                var c = fill.UniformColor;
                return c.Type == cdrColorType.cdrColorCMYK && c.CMYKCyan == 0 && c.CMYKMagenta == 0 && c.CMYKYellow == 0
                       && c.CMYKBlack == FillsFinish.K(GraniteFinish.Lettering);
            }
            catch { return false; }
        }

        /// <summary>
        /// The finish picker (owner's decision 2026-12-05): gives EVERY fillable part of the selection this finish, whether
        /// or not it is granite today: gray shapes, black and white shapes, cut lettering, color artwork, painted lettering,
        /// text, other picture fills, shapes with transparency. Each gets a granite's library picture for the finish and the
        /// granite tag (granite + finish), so grayscale, swap, Bring back and Which granite? treat it like any granite piece:
        ///   the granite: the shape's own (the library picture it shows, or the granite its tag remembers), else
        ///   <paramref name="pick"/> (the granite to apply, picked in the
        ///   Granite tab);
        ///   a shape that shows a finish gray (K10-K50) and remembers a granite is a grayed granite shape: it keeps the gray
        ///   of the new finish, and its granite comes back in that finish;
        ///   no granite (none picked yet) or no picture for the finish: the finish's gray, tagged with the finish and no
        ///   granite (pending), so the granite goes on when one is applied (counted in Missing for the note).
        ///   a grayed granite shape whose granite has no picture for the new finish: as no picture (gray, granite pending).
        /// A text stays text, all its letters take the finish. A paint mark (on the shape or the painted group around it) and a
        /// finish swatch's tag are not taken off: tags are not covered by CorelDRAW's undo, and the fill wins over them
        /// (<see cref="FillsPaints.StillPainted"/>, <see cref="FillsFinishes.ShowsSwatch"/>), so a painted shape given a finish
        /// no longer counts as painted, letters of the group that keep their paint still do, and Ctrl+Z gives the paint or
        /// swatch back with its mark. Cut lettering (K100) is left as it is (counted in Kept) when <paramref name="cutToo"/> is
        /// false. <paramref name="locked"/>: locked shapes already left out.
        /// </summary>
        public static FillsResult SetFinish(List<Shape> parts, GraniteFinish f, Granite pick, bool cutToo, int locked)
        {
            var r = Each(parts, "finish " + f, (s, res) =>
            {
                if (!cutToo && ShowsCut(s)) { res.Kept++; return; }
                FinishOne(s, f, pick, true, res);
            });
            r.Locked = locked;
            return r;
        }

        /// <summary>
        /// A granite click (Granite tab tile, favorites, library, Granite drop-down) on selected shapes that are NOT granite
        /// (no finish gray, no granite picture: color artwork, the beige face of an imported SVG, other pictures, a text whose
        /// letters all have their own color): each becomes a granite piece the way the finish picker makes one
        /// (<see cref="SetFinish"/>), with THIS granite in the shape's own finish: the finish its granite tag names (a face
        /// page's finish, a finish picked earlier and since colored over), else Polished. A picture missing for that finish
        /// gives the finish's gray with the granite pending (counted in Missing). Counted in Done and Converted. A face from
        /// the Shape Builder whose granite tag is gone falls back to its face page's finish
        /// (<see cref="DeepCarve.Corel.ShapeBuilder.SbFaces.FaceFinish"/>).
        /// </summary>
        public static FillsResult MakeGranite(IEnumerable<Shape> parts, Granite g)
        {
            var r = Each(parts, "granite piece", (s, res) =>
            {
                GraniteFinish? tagged = null;
                try { tagged = ReadTag(s)?.FinishValue; } catch { }
                if (!(tagged is GraniteFinish t0) || FillsFinish.IsPlain(t0)) tagged = DeepCarve.Corel.ShapeBuilder.SbFaces.FaceFinish(s);
                var f = tagged is GraniteFinish tf && !FillsFinish.IsPlain(tf) ? tf : GraniteFinish.Polish;
                if (FinishOne(s, f, g, false, res)) res.Converted++;
            });
            return r;
        }

        // the finish picker's work on one shape (also a granite click on a shape that is not granite): the shape gets a
        // granite's library picture for the finish and the granite tag, or the finish's gray with the granite pending.
        //   preferOwn (the finish picker): the shape's own granite first (the picture it shows, the granite its tag
        //   remembers), else pick; a grayed granite shape stays gray in
        //   the new finish. Without preferOwn (a granite click) the shape always gets pick.
        // True when the granite went on (Done), false when it is gray waiting for a granite (Missing).
        private static bool FinishOne(Shape s, GraniteFinish f, Granite pick, bool preferOwn, FillsResult res)
        {
            int k = FillsFinish.K(f);
            Granite own = null;
            if (preferOwn)
            {
                var old = ReadTag(s);
                if (Shows(s, out var shown, out _)) own = shown;
                // the granite a tag remembers counts while the shape still goes with it: a picture, a finish gray, or lettering
                // (K100) / white (K0), painted or not. A finish tag on a shape that shows a color now is left over (Ctrl+Z of
                // an earlier finish, or colored by hand): what the shape shows wins, and it takes the granite to apply.
                bool live = IsGranite(old) && (IsPattern(s) || FinishOf(s, old) != null || (old.FinishValue is GraniteFinish tf && FillsFinish.IsPlain(tf)));
                if (own == null && live) own = FillsLibrary.Find(old.Key) ?? FillsLibrary.FindByName(old.Name);
            }
            var g = own ?? pick;
            // a grayed granite shape: no picture, a finish gray, and a granite remembered that has the new finish
            bool grayed = own != null && !IsPattern(s) && FillsFinish.FromK(ShapeK(s)) is GraniteFinish now && !FillsFinish.IsPlain(now);
            if (grayed)
            {
                Box(s, out double bw, out double bh);
                if (!own.Has(f, bw > bh, FillsFinish.Picture(f) == GraniteFinish.Pitched && IsBasePiece(s))) grayed = false;   // no picture for this finish: gray, granite pending (below)
            }
            // a text with letters of several fills becomes one fill first (all its letters take the finish)
            if (MixedRuns(s) != null) s.Fill.ApplyUniformFill(ToolKit.Shade(k));
            var tag = new GraniteTag { Key = g?.Key, Name = g?.Name, Finish = f.ToString(), K = k };
            if (grayed)
            {
                // a grayed granite shape: the new finish's shade now, its granite comes back in that finish (a shape in the
                // other table's shade, an old K gray or a blue shade after Finish shades changed, takes the shade in use:
                // the user asked for this finish)
                bool inUse = true;
                try { inUse = ToolKit.ShadeInUse(s.Fill.UniformColor); } catch { }
                if (ShapeK(s) != k || !inUse) s.Fill.ApplyUniformFill(ToolKit.Shade(k));
            }
            else if (g == null || !Put(s, g, f, tag, null))
            {
                // no granite yet, or no picture for this finish: the finish's gray, granite pending
                s.Fill.ApplyUniformFill(ToolKit.Shade(k));
                tag = new GraniteTag { Finish = f.ToString(), K = k };
                res.Miss(g == null ? NoGranitePicked : "No " + FillsFinish.Words(f) + " finish for " + g.Name);
                WriteTag(s, tag);
                return false;
            }
            WriteTag(s, tag);
            res.Done++;
            return true;
        }

        /// <summary>
        /// A granite click's split of the selection's parts (<see cref="PickerParts"/>): true for a shape that already is
        /// granite (a finish gray K10-K50, lettering K100 / white K0, a library picture, a granite tag the fill still goes
        /// with), which <see cref="Apply"/> handles as before; false for the rest, which <see cref="MakeGranite"/> turns into
        /// granite pieces. Black cut lettering (K100) is never turned into granite by a granite click.
        /// </summary>
        public static bool TakesGranite(Shape s)
        {
            var f = FinishOf(s, ReadTag(s));
            if (f == null) return ShowsCut(s);   // K100 with transparency: left alone (Apply skips it), never made granite
            return FillsFinish.IsPlain(f.Value) || HasGraniteLetters(s, f.Value);
        }

        /// <summary>
        /// True for a granite shape that is a stone part (a finish gray K10-K50 or a granite picture), not lettering (K100) or
        /// white (K0). A granite click on a selection holding one is a granite swap: only the granite shapes change and the
        /// rest (artwork, an emblem, colored text) is left alone, as before (<see cref="FillsActions.Apply"/>).
        /// </summary>
        public static bool IsStonePart(Shape s)
        {
            var f = FinishOf(s, ReadTag(s));
            return f != null && !FillsFinish.IsPlain(f.Value) && HasGraniteLetters(s, f.Value);
        }

        /// <summary>
        /// Why a granite click never turns this shape into granite, or null: paint or leaf (the Paint tool's mark, or a
        /// paint color put on from the palette: <see cref="FillsPaints.PaintOwner"/>), a finish swatch
        /// (<see cref="FillsFinishes.Of"/>), or a see-through shape (any transparency: highlights and shadows, black or
        /// white with transparency). The finish picker still changes these when asked for a finish.
        /// </summary>
        public static string KeepsOwn(Shape s)
        {
            try { if (FillsPaints.PaintOwner(s) != null) return "painted"; } catch { }
            try { if (FillsFinishes.Of(s) != null) return "finish swatch"; } catch { }
            if (HasTransparency(s)) return "see-through";
            return null;
        }

        /// <summary>
        /// Puts one finish of a granite on a shape. <paramref name="keep"/> is a tile placement to restore; null makes
        /// fresh tiles. False when the granite has no file for the finish (the shape is then not changed).
        /// Lettering (K100) and White (K0) are no granite picture: the shape keeps its plain gray, and paint or leaf on
        /// it stays. An old drawing's stain colour on the tag (<see cref="FillsOldStains"/>) becomes the matching paint
        /// color (a plain-gray stain its gray), and the stain is dropped from the tag.
        /// <paramref name="basePiece"/> (owner, 2026-12-10): the shape is a base or sub-base, so Rock Pitch is the long base
        /// strip (Horizontal.fil / Vertical.fil); a top piece gets the rock face photo (Rough.fil). Null: worked out from the
        /// shape (<see cref="IsBasePiece"/>; a shape that is not known to be a base is a top piece).
        /// </summary>
        public static bool Put(Shape s, Granite g, GraniteFinish f, GraniteTag tag, TilePlace keep, bool? basePiece = null)
        {
            if (FillsFinish.IsPlain(f))
            {
                PutPlain(s, f, tag);
                return true;
            }
            Box(s, out double w, out double h);
            bool onBase = FillsFinish.Picture(f) == GraniteFinish.Pitched && (basePiece ?? IsBasePiece(s));
            var file = PictureFor(g, f, w, h, onBase);
            if (file == null) return false;
            // the size one stretched picture is given: the box, or for the rock face photo on a top piece the box covered in
            // the photo's own proportion (FillsFinish.Covered)
            var (sw, sh) = FillsFinish.StretchSize(f, onBase, FillsFinish.Covered(f, onBase) ? FillsLibrary.Aspect(file) : 1, w, h);

            if (FillsFinish.Stretched(f) && keep != null && (Math.Abs(keep.W - sw) > sw * 0.01 || Math.Abs(keep.H - sh) > sh * 0.01))
                keep = null;   // the shape changed size since: a stretched picture must fit it again
            bool text = ToolKit.IsText(s);
            if (text)
            {
                // a text keeps its letters (never resized or converted, so it stays editable): a stretched picture
                // (Starburst, Rock pitch) covers the text's box, or is repeated at the tile limit on a very long line
                // (a text whose letters all have their own color takes nothing: callers skip it, see HasGraniteLetters)
                foreach (var fill in GraniteFills(s, FillsFinish.K(f)))
                {
                    fill.ApplyPatternFill(cdrPatternFillType.cdrBitmapPattern, file);
                    var tp = fill.Pattern;
                    if (keep != null) Place(tp, keep);
                    else if (FillsFinish.Stretched(f)) StretchText(tp, sw, sh);
                    else Tiles(tp, TileSize(g, file));
                }
                tag.Stain = null; tag.Paint = null;
                tag.Tile = keep;   // kept in the tag, so Ctrl+Z of "Bring back granite" does not lose a moved tile
                return true;
            }
            if (FillsFinish.Stretched(f) && keep == null && Math.Max(sw, sh) > MaxTile) { Big(s, file, w, h, sw, sh); tag.Tile = null; return true; }

            s.Fill.ApplyPatternFill(cdrPatternFillType.cdrBitmapPattern, file);
            var p = s.Fill.Pattern;
            if (keep != null) Place(p, keep);
            else if (FillsFinish.Stretched(f)) Stretch(p, sw, sh);
            else Tiles(p, TileSize(g, file));
            tag.Stain = null; tag.Paint = null;
            tag.Tile = keep;
            return true;
        }

        /// <summary>
        /// True when the shape is a base piece for the granite pictures (owner, 2026-12-10: a Base, a Sub-base, a
        /// Columbarium's base part; <see cref="FillsFinish.IsBaseRole"/>): its piece type (Tools\Pieces, also worked out from
        /// the stone builders' parts and the shape's name), or the Shape Builder's part role or piece role in its tag. Any
        /// shape not known to be a base is a top piece.
        /// </summary>
        public static bool IsBasePiece(Shape s)
        {
            try
            {
                var role = PieceRoles.Get(s);
                if (role != null) return FillsFinish.IsBaseRole(role.Key);
            }
            catch { }
            try
            {
                var t = ToolKit.GetTag(s, DeepCarve.Corel.ShapeBuilder.SbDraw.Tag);
                if (!string.IsNullOrEmpty(t) && t.TrimStart().StartsWith("{"))
                {
                    var o = Newtonsoft.Json.Linq.JObject.Parse(t);
                    return FillsFinish.IsBaseRole((string)o["pieceRole"]) || FillsFinish.IsBaseRole((string)o["part"]);
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// The picture <see cref="Put"/> fills a shape of this box (w × h inches) with: the finish's file (Steeled: the one
        /// DeepCarve makes, FillsSteeled); Rock Pitch on a base (<paramref name="basePiece"/>) Horizontal.fil when the box is
        /// wider than tall, else Vertical.fil, on a top piece Rough.fil. Null when the granite has none. The Shape Builder
        /// docker uses the same pick for each face it shows (SbGranites.BridgeFills).
        /// </summary>
        public static string PictureFor(Granite g, GraniteFinish f, double w, double h, bool basePiece = false) => g?.File(f, w > h, basePiece);

        /// <summary>
        /// One repeated tile of a granite picture (Polished, Steeled, Sawn), in inches: the granite's tile size wide, the
        /// picture's own proportion high. Starburst and Rock pitch are not repeated: one picture covers the shape's box.
        /// </summary>
        public static (double W, double H) TileSize(Granite g, string file) => (g.Size, g.Size * FillsLibrary.Aspect(file));

        // the size a picture is fitted to: the shape's box; for paragraph text the box of its letters in this frame (the
        // frame can be much bigger than the lines in it)
        private static void Box(Shape s, out double w, out double h)
        {
            s.GetBoundingBox(out double x, out double y, out w, out h);
            Curve lines = null;
            try
            {
                if (!ToolKit.IsText(s) || s.Text.IsArtisticText) return;
                lines = s.Text.Frame.Range.TextLineRects;
                if (lines == null) return;
                lines.GetBoundingBox(out double lx, out double ly, out double lw, out double lh);
                if (lw > 0.01 && lh > 0.01 && lw <= w * 1.01 + 0.01 && lh <= h * 1.01 + 0.01) { w = lw; h = lh; }
            }
            catch { }
            finally
            {
                // a free-standing curve: let it go now, not when the document may already be closed
                if (lines != null) { try { System.Runtime.InteropServices.Marshal.ReleaseComObject(lines); } catch { } }
            }
        }

        // Lettering (K100) / White (K0): no granite picture. The shape keeps (or gets back) its plain gray; a color on it
        // (paint, leaf, artwork) stays. The paint it had when it was grayed comes back. An old drawing's stain on the tag:
        // a colored stain or leaf becomes its paint color (marked as paint, so the proof lists it), a plain-gray stain
        // (Dark Gray K80...) its gray.
        private static void PutPlain(Shape s, GraniteFinish f, GraniteTag tag)
        {
            int k = FillsFinish.K(f);
            var paint = FillsPaints.Find(tag.Paint) ?? FillsOldStains.PaintFor(tag.Stain);
            int? stainK = FillsOldStains.PlainK(tag.Stain);   // read before the stain is dropped from the tag below
            int want = stainK ?? k;
            bool plainGray = stainK != null;                  // an old plain-gray stain stays that plain K gray
            bool old = tag.Stain != null;
            // the paint stays remembered in the tag (an old stain as its paint color): tags are not covered by CorelDRAW's
            // undo, so after Ctrl+Z of "Bring back granite" the gray lettering can still get its paint back. Taking the
            // paint off, painting and the finish picker forget it.
            tag.Stain = null;
            tag.Paint = paint?.Name;
            tag.Tile = null;
            bool mixed = MixedRuns(s) != null;
            if (paint != null && !mixed)
            {
                // the shape itself shows a color (painted since): that paint stays. Only its own fill counts: a part of a
                // painted group whose first parts already got their paint back still gets its own
                if (ShapeK(s) < 0) return;
                FillsPaints.PutKept(s, paint, k);
                if (old) Log.Write("tools: granite: an old stain color became " + paint.Name);
                return;
            }
            int now = ShapeK(s);
            if (now < 0) return;                                  // a color, leaf or picture stays
            if (plainGray ? PlainShapeK(s) == want : now == want) return;   // the right gray already
            GrayTo(s, want, plainGray);
        }

        // a stretched picture over a text's box; over the tile limit it is kept in proportion and repeated
        private static void StretchText(PatternFill p, double w, double h)
        {
            double big = Math.Max(w, h);
            if (big <= MaxTile) { Stretch(p, Math.Max(w, 0.01), Math.Max(h, 0.01)); return; }
            double k = MaxTile / big;
            Stretch(p, Math.Max(w * k, 0.01), Math.Max(h * k, 0.01));
        }

        // Repeated tiles at the granite's size (a granite switched to another gets the new granite's size).
        private static void Tiles(PatternFill p, (double W, double H) tile)
        {
            p.TransformWithShape = false;
            p.TileWidth = tile.W;
            p.TileHeight = tile.H;
            p.OriginX = 0;
            p.OriginY = 0;
        }

        // One picture the size of the shape. The origin is left at 0, 0 (CorelDRAW lays the tile out from the
        // shape itself), so the one tile covers the shape.
        private static void Stretch(PatternFill p, double w, double h)
        {
            p.TransformWithShape = false;
            p.TileWidth = w;
            p.TileHeight = h;
            p.OriginX = 0;
            p.OriginY = 0;
        }

        // A stretched finish on a shape over the tile limit: shrink the shape, fill it, let the fill grow with it.
        // sw x sh: the picture's size on the full shape (the box, or covering it: FillsFinish.StretchSize)
        private static void Big(Shape s, string file, double w, double h, double sw, double sh)
        {
            double k = MaxTile / Math.Max(sw, sh);
            double cx = s.CenterX, cy = s.CenterY;
            s.SetSizeEx(cx, cy, w * k, h * k);
            try
            {
                s.Fill.ApplyPatternFill(cdrPatternFillType.cdrBitmapPattern, file);
                var p = s.Fill.Pattern;
                Stretch(p, sw * k, sh * k);
                p.TransformWithShape = true;
            }
            finally { s.SetSizeEx(cx, cy, w, h); }
        }

        private static void Place(PatternFill p, TilePlace t)
        {
            p.TransformWithShape = t.WithShape;
            if (t.W > 0) p.TileWidth = t.W;
            if (t.H > 0) p.TileHeight = t.H;
            p.OriginX = t.X;
            p.OriginY = t.Y;
            try { p.RotationAngle = t.Rot; p.SkewAngle = t.Skew; p.MirrorFill = t.Mirror; } catch { }
        }

        private static TilePlace Read(PatternFill p)
        {
            var t = new TilePlace { W = p.TileWidth, H = p.TileHeight, X = p.OriginX, Y = p.OriginY, WithShape = p.TransformWithShape };
            try { t.Rot = p.RotationAngle; t.Skew = p.SkewAngle; t.Mirror = p.MirrorFill; } catch { }
            return t;
        }
    }
}
