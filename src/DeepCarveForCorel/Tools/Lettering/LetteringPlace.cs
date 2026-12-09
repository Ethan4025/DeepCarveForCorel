using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One piece of lettering (a text object) as the lettering checks see it.</summary>
    internal sealed class LetterText
    {
        public Shape Shape;
        public PieceBox Box;
        public string Words;
        /// <summary>The cut type marked on the text or on a group it is in (e.g. "V sunk"), or null.</summary>
        public string Cut;
        /// <summary>The text is the hidden lettering of an outline letter / preset group (that group), or null.</summary>
        public Shape Owner;
        public bool Locked;
    }

    /// <summary>A granite piece of the page (tablet, base, ...).</summary>
    internal sealed class StonePiece
    {
        public Shape Shape;
        public int Id;
        public PieceBox Box;
        /// <summary>A name for the person: the builder part, the object's name, or "Piece 2 (24 × 12 in)".</summary>
        public string Name;
    }

    /// <summary>A panel (a closed shape that is not a piece, lying on a piece) and the gray it is shown with.</summary>
    internal sealed class PanelSpot
    {
        public Shape Shape;
        public int Id;
        public PieceBox Box;
        /// <summary>Its shop gray (K), or -1 for any other fill.</summary>
        public int K;
    }

    /// <summary>How light a granite is, for the cut-type advisor.</summary>
    internal enum Lightness { Unknown, Dark, Medium, Light }

    /// <summary>
    /// Where lettering sits: the page's granite pieces, the panels on them, the lettering itself, and how light the
    /// granite is. Read in inches (the caller sets the units: <see cref="ToolKit.Look{T}"/> or <see cref="ToolKit.Run"/>).
    /// Never changes the drawing.
    /// </summary>
    internal sealed class StonePage
    {
        /// <summary>On the lot number text this group writes: "1". It is never counted or checked as lettering.</summary>
        public const string LotTag = "DeepCarveLotNumber";

        public Page Page;
        public readonly List<StonePiece> Pieces = new List<StonePiece>();
        public readonly List<PanelSpot> Panels = new List<PanelSpot>();
        public readonly List<LetterText> Texts = new List<LetterText>();
        /// <summary>Monu-Cad lettering (Import Monu-Cad: filled outlines carrying their words, <see cref="MonuCadWords"/>):
        /// counted with the text (owner, 2026-12-08), never checked as text. Shape is the lettering block.</summary>
        public readonly List<LetterText> Outlined = new List<LetterText>();

        /// <summary>The lettering that counts: the text and the Monu-Cad lettering.</summary>
        public IEnumerable<LetterText> Counted => Texts.Concat(Outlined);

        /// <summary>Reads a page: pieces, panels and lettering (inches).</summary>
        public static StonePage Read(Page page)
        {
            var sp = new StonePage { Page = page };
            if (page == null) return sp;

            var tops = new List<Tuple<Shape, PieceItem>>();
            var leaves = new List<Tuple<Shape, PieceBox, bool>>();       // shape, box, locked
            var outlined = new HashSet<int>();                            // the parts of Monu-Cad lettering (never a panel)
            int z = 0;
            foreach (Layer l in page.Layers)
            {
                bool lockedLayer;
                try
                {
                    if (l.IsSpecialLayer || !l.Visible || ShapesPreview.IsPreviewLayer(l)) continue;
                    if (string.Equals(l.Name, Tools.Pieces.JointLayerName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(l.Name, "Notes", StringComparison.OrdinalIgnoreCase)) continue;    // the designer's notes are not on the stone
                    lockedLayer = !l.Editable || l.Master;
                }
                catch { continue; }
                foreach (Shape s in l.Shapes)
                {
                    z--;
                    try
                    {
                        if (Skip(s)) continue;
                        bool locked = lockedLayer;
                        try { locked |= s.Locked; } catch { }
                        var kind = KindOf(s);
                        if (kind != null) tops.Add(Tuple.Create(s, new PieceItem(s.StaticID, Box(s), kind.Value, z)));
                        // Monu-Cad lettering on any top-level shape but a stone preview (KindOf is null only for that)
                        if (kind != null) ReadOutlined(sp, s, locked, outlined);
                        foreach (var leaf in ToolKit.Leaves(s))
                        {
                            if (Skip(leaf)) continue;
                            bool lk = locked;
                            try { lk |= leaf.Locked; } catch { }
                            leaves.Add(Tuple.Create(leaf, Box(leaf), lk));
                        }
                    }
                    catch (Exception ex) { Log.Write("lettering: shape not read: " + ex.Message); }
                }
            }

            var items = tops.Select(t => t.Item2).ToList();
            var pieces = PiecesGeometry.Classify(items);
            int n = 0;
            foreach (var t in tops.Where(t => pieces.Contains(t.Item2.Id)).OrderByDescending(t => t.Item2.Box.T).ThenBy(t => t.Item2.Box.L))
            {
                n++;
                sp.Pieces.Add(new StonePiece { Shape = t.Item1, Id = t.Item2.Id, Box = t.Item2.Box, Name = PieceName(t.Item1, t.Item2.Box, n) });
            }
            var pieceIds = new HashSet<int>(sp.Pieces.Select(p => p.Id));

            foreach (var lf in leaves)
            {
                var s = lf.Item1;
                if (ToolKit.IsText(s))
                {
                    var t = ReadText(s, lf.Item2, lf.Item3);
                    if (t != null) sp.Texts.Add(t);
                    continue;
                }
                int id;
                try { id = s.StaticID; } catch { continue; }
                if (outlined.Contains(id)) continue;                                  // Monu-Cad lettering, not a panel
                if (pieceIds.Contains(id) || lf.Item2.Area < 0.5 || !PanelLike(s) || IsPieceLike(s)) continue;   // a panel is never tiny
                if (EngravingTypes.PartOf(s) != null) continue;                      // a part of an outline letter
                if (InLettering(s)) continue;                                         // lettering in curves
                var b = lf.Item2;
                var panelTag = ToolKit.GetTag(s, PanelsBuilder.Tag);
                // a sunk panel's shadow is never the panel (round 6, 2026-12-09)
                bool panel = panelTag != null && panelTag != "outline" && panelTag != PanelsBuilder.Shadow;
                if (!panel)
                {
                    // an untagged shape counts only when it lies on a noticeably larger piece
                    panel = sp.Pieces.Any(p => p.Box.Area > b.Area * 1.1 && Holds(p.Box, b));
                }
                if (panel) sp.Panels.Add(new PanelSpot { Shape = s, Id = id, Box = b, K = ToolKit.GrayK(s) });
            }
            return sp;
        }

        /// <summary>The piece a box sits on: the smallest piece holding half or more of it; null when none.</summary>
        public StonePiece PieceOf(PieceBox b)
        {
            StonePiece best = null;
            foreach (var p in Pieces)
            {
                if (PiecesGeometry.Fraction(b, p.Box) < 0.5) continue;
                if (best == null || p.Box.Area < best.Box.Area) best = p;
            }
            return best;
        }

        /// <summary>The panel a box lies inside (the smallest), or null: the box is on the piece's face.</summary>
        public PanelSpot PanelOf(PieceBox b, Shape own = null)
        {
            var mine = new HashSet<int>();
            if (own != null)
            {
                try { mine.Add(own.StaticID); foreach (var l in ToolKit.Leaves(own)) mine.Add(l.StaticID); } catch { }
            }
            PanelSpot best = null;
            foreach (var p in Panels)
            {
                if (mine.Contains(p.Id) || !Holds(p.Box, b)) continue;
                if (best == null || p.Box.Area < best.Box.Area) best = p;
            }
            return best;
        }

        // ------------------------------------------------------------ lettering

        /// <summary>The Monu-Cad lettering blocks in a top-level shape (visible, not left off plots), with the ids of
        /// their parts, so those parts are never taken for panels.</summary>
        private static void ReadOutlined(StonePage sp, Shape top, bool locked, HashSet<int> parts)
        {
            var found = new List<Shape>();
            MonuCadWords.Collect(top, found);
            foreach (var m in found)
            {
                try
                {
                    bool visible = true;
                    try { visible = m.Visible; } catch { }
                    if (!visible || ToolKit.GetTag(m, PlotDraw.Tag) == "omit") continue;
                    bool lk = locked;
                    try { lk |= m.Locked; } catch { }
                    sp.Outlined.Add(new LetterText { Shape = m, Box = Box(m), Words = MonuCadWords.Of(m), Cut = CutOf(m), Locked = lk });
                    try { parts.Add(m.StaticID); } catch { }
                    foreach (var leaf in ToolKit.Leaves(m)) { try { parts.Add(leaf.StaticID); } catch { } }
                }
                catch (Exception ex) { Log.Write("lettering: Monu-Cad lettering not read: " + ex.Message); }
            }
        }

        private static LetterText ReadText(Shape s, PieceBox box, bool locked)
        {
            Shape owner = null;
            var part = EngravingTypes.PartOf(s);
            if (part == "letters")
            {
                try { owner = s.ParentGroup; } catch { }
            }
            else
            {
                bool visible = true;
                try { visible = s.Visible; } catch { }
                if (!visible) return null;
                if (ToolKit.GetTag(s, PlotDraw.Tag) == "omit") return null;
            }
            if (owner != null) { try { box = Box(owner); } catch { } }
            return new LetterText { Shape = s, Box = box, Words = TextGeometry.Words(s), Cut = CutOf(s), Owner = owner, Locked = locked };
        }

        /// <summary>The cut type on a shape or on the nearest group around it that has one. A type set by the user (on the
        /// shape or a group around it) wins; else the type the shop's color table gives the shape's fill (EngravingByColor).</summary>
        internal static string CutOf(Shape s)
        {
            var at = s;
            string byColor = null;
            for (int depth = 0; at != null && depth < 20; depth++)
            {
                var t = EngravingTypes.Of(at);
                if (t != null)
                {
                    bool auto = false;
                    try { auto = EngravingByColor.IsAuto(at); } catch { }
                    if (!auto) return t;
                    if (byColor == null) byColor = t;
                }
                try { at = at.ParentGroup; } catch { at = null; }
            }
            if (byColor != null) return byColor;
            try { return EngravingByColor.TypeFor(s); } catch { return null; }
        }

        private static bool InLettering(Shape s)
        {
            // curves marked with a cut type (lettering converted to curves) are lettering, not a panel. Only a type set by
            // hand counts here: a panel filled Polished K30 must stay a panel when the shop's color table types K30
            // (EngravingByColor), so a type that comes from the fill color (marker or live) is not looked at.
            string cut = null;
            var at = s;
            for (int depth = 0; at != null && depth < 20 && cut == null; depth++)
            {
                var t = ToolKit.GetTag(at, EngravingTypes.Tag);
                bool auto = false;
                try { auto = EngravingByColor.IsAuto(at); } catch { }
                if (!string.IsNullOrWhiteSpace(t) && !auto) cut = t;
                try { at = at.ParentGroup; } catch { at = null; }
            }
            if (cut == null) return false;
            return !cut.ToLowerInvariant().Contains("panel");
        }

        // ------------------------------------------------------------ shapes

        internal static bool Skip(Shape s)
        {
            try
            {
                if (s.Type == cdrShapeType.cdrGuidelineShape) return true;
                if (Proofs.ProofInfoBar.IsInfoBar(s)) return true;
                if (Tools.Pieces.IsJoint(s)) return true;
                if (ToolKit.GetTag(s, LotTag) != null) return true;
            }
            catch { return true; }
            return false;
        }

        internal static PieceBox Box(Shape s)
        {
            double x, y, w, h;
            s.GetBoundingBox(out x, out y, out w, out h);
            return PieceBox.FromXYWH(x, y, w, h);
        }

        internal static bool Holds(PieceBox outer, PieceBox inner, double tol = 1e-3)
            => outer.L <= inner.L + tol && outer.B <= inner.B + tol && outer.R >= inner.R - tol && outer.T >= inner.T - tol;

        /// <summary>The one piece-kind rule (<see cref="PieceKinds.KindOf"/>): a JSON piece tag counts as marked here too.</summary>
        private static PieceKind? KindOf(Shape s) => PieceKinds.KindOf(s);

        internal static bool IsPieceLike(Shape s)
        {
            try
            {
                if (ToolKit.GetTag(s, Tools.Pieces.PieceTag) == "1") return true;
                if (ToolKit.GetTag(s, FillsGranite.TagName) != null) return true;
                return PlotDraw.HasGranite(s);
            }
            catch { return true; }
        }

        private static bool PanelLike(Shape s)
        {
            try
            {
                var t = s.Type;
                if (t == cdrShapeType.cdrRectangleShape || t == cdrShapeType.cdrEllipseShape || t == cdrShapeType.cdrPolygonShape || t == cdrShapeType.cdrPerfectShape) return true;
                return t == cdrShapeType.cdrCurveShape && s.Curve.Closed;
            }
            catch { return false; }
        }

        private static string PieceName(Shape s, PieceBox b, int n)
        {
            string name = null;
            try { name = ShapesBuilder.Read(s)?.Part; } catch { }
            if (string.IsNullOrWhiteSpace(name)) { try { name = s.Name; } catch { } }
            var size = ToolDialogs.Num(Math.Round(b.W, 2)) + " × " + ToolDialogs.Num(Math.Round(b.H, 2)) + " in";
            if (string.IsNullOrWhiteSpace(name) || name.StartsWith("Group of", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Curve", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Rectangle", StringComparison.OrdinalIgnoreCase))
                return "Piece " + n + " (" + size + ")";
            name = name.Trim();
            return char.ToUpperInvariant(name[0]) + name.Substring(1) + " (" + size + ")";
        }

        // ------------------------------------------------------------ granite

        private static readonly Dictionary<string, Lightness> Known = new Dictionary<string, Lightness>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The granite's name on a piece (from our tag), or null.</summary>
        internal static string GraniteName(Shape piece, out string key)
        {
            key = null;
            foreach (var s in new[] { piece }.Concat(ToolKit.Leaves(piece)))
            {
                var tag = FillsGranite.ReadTag(s);
                if (tag != null && (tag.Key != null || tag.Name != null)) { key = tag.Key; return tag.Name ?? tag.Key; }
            }
            return null;
        }

        /// <summary>How light the granite on a piece is: from its polished picture when the library has it, else from its name.</summary>
        internal static Lightness LightnessOf(StonePiece piece, out string granite)
        {
            granite = null;
            if (piece == null) return Lightness.Unknown;
            granite = GraniteName(piece.Shape, out var key);
            if (granite == null && key == null) return Lightness.Unknown;
            var id = key ?? granite;
            lock (Known) { if (Known.TryGetValue(id, out var known)) return known; }
            var l = Lightness.Unknown;
            try
            {
                var g = (key != null ? FillsLibrary.Find(key) : null) ?? FillsLibrary.FindByName(granite);
                if (g != null && granite == null) granite = g.Name;
                var file = g?.File(GraniteFinish.Polish, true) ?? g?.File(GraniteFinish.Polish, false);
                var lum = file == null ? null : Luminance(file);
                if (lum != null) l = lum < 0.33 ? Lightness.Dark : lum > 0.58 ? Lightness.Light : Lightness.Medium;
            }
            catch (Exception ex) { Log.Write("lettering: granite picture not read: " + ex.Message); }
            if (l == Lightness.Unknown) l = ByName(granite ?? key);
            lock (Known) { Known[id] = l; }
            return l;
        }

        /// <summary>Average brightness of a picture, 0 (black) .. 1 (white), read small; null when unreadable.</summary>
        private static double? Luminance(string file)
        {
            try
            {
                using (var fs = File.OpenRead(file))
                {
                    var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                    double sc = Math.Min(1.0, 48.0 / Math.Max(1, Math.Max(frame.PixelWidth, frame.PixelHeight)));
                    BitmapSource src = frame;
                    if (sc < 1) src = new TransformedBitmap(frame, new ScaleTransform(sc, sc));
                    var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                    int w = conv.PixelWidth, h = conv.PixelHeight;
                    if (w <= 0 || h <= 0) return null;
                    var px = new byte[w * h * 4];
                    conv.CopyPixels(px, w * 4, 0);
                    double sum = 0;
                    for (int i = 0; i < px.Length; i += 4) sum += (0.0722 * px[i] + 0.7152 * px[i + 1] + 0.2126 * px[i + 2]) / 255.0;
                    return sum / (w * h);
                }
            }
            catch (Exception ex) { Log.Write("lettering: granite picture unreadable " + Path.GetFileName(file) + ": " + ex.Message); return null; }
        }

        private static Lightness ByName(string name)
        {
            var n = (name ?? "").ToLowerInvariant();
            if (n.Length == 0) return Lightness.Unknown;
            string[] dark = { "black", "jet", "ebony", "midnight", "absolute", "nero", "dark", "impala", "blue pearl", "emerald pearl", "galaxy", "charcoal" };
            string[] light = { "white", "gray", "grey", "light", "bethel", "salisbury", "barre", "silver", "cloud", "pearl white", "sierra", "georgia" };
            if (dark.Any(n.Contains)) return Lightness.Dark;
            if (light.Any(n.Contains)) return Lightness.Light;
            if (new[] { "red", "pink", "mahogany", "brown", "rose", "mountain", "autumn", "green" }.Any(n.Contains)) return Lightness.Medium;
            return Lightness.Unknown;
        }
    }
}
