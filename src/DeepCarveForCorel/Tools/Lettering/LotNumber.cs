using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The lot number: a typed number put in a corner of a granite piece, in the font, size, corner, alignment and
    /// paint the settings give. It is tagged "DeepCarveLotNumber" = "1", so it is never counted or checked as
    /// lettering, and a piece has one lot number (a new one replaces the old).
    /// </summary>
    internal static class LotNumber
    {
        internal const string SizeKey = "lettering.lot-size";
        internal const string InsetKey = "lettering.lot-inset";
        internal const string FontKey = "lettering.lot-font";
        internal const string CornerKey = "lettering.lot-corner";
        internal const string AlignKey = "lettering.lot-align";
        internal const string PaintKey = "lettering.lot-paint";
        internal const string LastKey = "lettering.lot-last";        /// <summary>On the lot number: the StaticID of the piece it belongs to.</summary>
        internal const string PieceOfTag = "DeepCarveLotPiece";

        internal const string DefaultFont = "MLC Vermarco SR";
        internal const double DefaultSize = 0.675;
        internal const double DefaultInset = 0.5;
        /// <summary>On/off: the lot number in all capitals.</summary>
        internal const string CapsKey = "lettering.lot-caps";
        internal static readonly string[] Corners = { "Bottom right", "Bottom left", "Top right", "Top left" };
        internal static readonly string[] Aligns = { "Toward the corner", "Left", "Center", "Right" };
        internal const string NoPaint = "None";

        /// <summary>A paint for the lot number: its name and RGB.</summary>
        internal sealed class Paint
        {
            public string Name;
            public byte R, G, B;
        }

        /// <summary>The paints to choose from: the Granite group's paint list (<see cref="FillsPaints.All"/>).</summary>
        internal static List<Paint> Paints()
        {
            var list = new List<Paint>();
            foreach (var p in FillsPaints.All)
            {
                var rgb = p == null ? null : Hex(p.Hex);
                if (rgb == null || string.IsNullOrWhiteSpace(p.Name)) continue;
                list.Add(new Paint { Name = p.Name.Trim(), R = rgb[0], G = rgb[1], B = rgb[2] });
            }
            return list;
        }

        private static byte[] Hex(string hex)
        {
            var h = (hex ?? "").Trim().TrimStart('#');
            if (h.Length != 6) return null;
            try { return new[] { byte.Parse(h.Substring(0, 2), NumberStyles.HexNumber), byte.Parse(h.Substring(2, 2), NumberStyles.HexNumber), byte.Parse(h.Substring(4, 2), NumberStyles.HexNumber) }; }
            catch { return null; }
        }

        /// <summary>The index of a saved word in a list (any case), or the fallback.</summary>
        private static int IndexOf(string[] list, string saved, int fallback)
        {
            int i = Array.FindIndex(list, x => x.Equals((saved ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            return i < 0 ? fallback : i;
        }

        // ------------------------------------------------------------ the tool

        internal static void Run(ToolArgs a)
        {
            var doc = ToolKit.Doc;
            var sel = ToolKit.Selection(0);
            StonePiece piece = null;
            var sp = ToolKit.Look(d => StonePage.Read(d.ActivePage));
            if (sp.Pieces.Count == 0) throw new ToolStop("There is no granite piece on this page. Put granite on the piece (or mark it a granite piece) first.");
            if (sel != null && sel.Count > 0)
            {
                var ids = new HashSet<int>();
                foreach (Shape s in sel) { try { ids.Add(s.StaticID); } catch { } }
                piece = sp.Pieces.FirstOrDefault(p => ids.Contains(p.Id));
                if (piece == null)
                {
                    PieceBox box = default(PieceBox);
                    bool got = ToolKit.Look(d => { try { double x, y, w, h; sel.GetBoundingBox(out x, out y, out w, out h); box = PieceBox.FromXYWH(x, y, w, h); return true; } catch { return false; } });
                    if (got) piece = sp.PieceOf(box);
                }
                if (piece == null) throw new ToolStop("Select the granite piece (or something on it) that gets the lot number.");
            }
            else
            {
                if (sp.Pieces.Count > 1) throw new ToolStop("Select the granite piece that gets the lot number (this page has " + sp.Pieces.Count + " pieces).");
                piece = sp.Pieces[0];
                if (!ToolDialogs.Confirm("Lot number", "Nothing is selected. Put the lot number on " + piece.Name + "?", "Use this piece", "Cancel")) return;
            }
            if (LetteringPresets.LayerLocked(piece.Shape) && LetteringPresets.LayerLocked(doc.ActiveLayer))
                throw new ToolStop("The piece and the active layer are locked. Unlock a layer first.");

            var paints = Paints();
            var paintNames = new[] { NoPaint }.Concat(paints.Select(p => p.Name)).ToArray();
            int paintAt = Math.Max(0, Array.FindIndex(paintNames, n => n.Equals(ToolSettings.Text(PaintKey, NoPaint) ?? NoPaint, StringComparison.OrdinalIgnoreCase)));
            var r = ToolDialogs.Form("Lot number", "Puts the lot number in a corner of " + piece.Name + ".",
                new FormField { Key = "number", Label = "Lot number", Kind = "text", Value = ToolSettings.Text(LastKey, "") },
                new FormField { Key = "corner", Label = "Corner", Kind = "choice", Options = Corners, Value = IndexOf(Corners, ToolSettings.Text(CornerKey), 0) },
                new FormField { Key = "align", Label = "Alignment", Kind = "choice", Options = Aligns, Value = IndexOf(Aligns, ToolSettings.Text(AlignKey), 0) },
                new FormField { Key = "size", Label = "Letter height", Kind = "length", Value = ToolSettings.Number(SizeKey, DefaultSize), Min = 0.05, Max = 6 },
                new FormField { Key = "caps", Label = "All capitals", Kind = "check", Value = ToolSettings.Switch(CapsKey, true) },
                new FormField { Key = "font", Label = "Font", Kind = "text", Value = ToolSettings.Text(FontKey, DefaultFont) },
                new FormField { Key = "paint", Label = "Paint", Kind = "choice", Options = paintNames, Value = paintAt, Help = "None: cut only, shown in the lettering gray." });
            if (r == null) return;
            var number = ((string)r["number"] ?? "").Trim();
            if (number.Length == 0) throw new ToolStop("Type the lot number.");
            if (number.Length > 40) throw new ToolStop("Keep the lot number to 40 characters or fewer.");
            bool caps = r.ContainsKey("caps") && r["caps"] is bool cb && cb;
            if (caps) number = number.ToUpperInvariant();
            var corner = Corners[Clamp((int)r["corner"], Corners.Length)];
            var align = Aligns[Clamp((int)r["align"], Aligns.Length)];
            double size = Convert.ToDouble(r["size"], CultureInfo.InvariantCulture);
            var font = ((string)r["font"] ?? "").Trim();
            if (font.Length == 0) font = DefaultFont;
            var paint = paintNames[Clamp((int)r["paint"], paintNames.Length)];
            ToolSettings.RememberText(LastKey, number);
            ToolSettings.RememberText(CornerKey, corner);
            ToolSettings.RememberText(AlignKey, align);
            ToolSettings.RememberText(FontKey, font);
            ToolSettings.RememberText(PaintKey, paint);
            ToolSettings.RememberNumber(SizeKey, size);
            ToolSettings.RememberSwitch(CapsKey, caps);
            if (!LetteringFonts.Installed(font) &&
                !ToolDialogs.Confirm("Lot number", "The font \"" + font + "\" is not installed on this computer; CorelDRAW will show another font. Go ahead?", "Go ahead", "Cancel"))
                return;

            double inset = Inset();
            int replaced = 0;
            Shape made = null;
            ToolKit.Run("Lot number", d =>
            {
                replaced = RemoveOld(d.ActivePage, piece.Id);
                // review, owner 2026-12-08: CorelDRAW's own spelling of the name (a name typed differently is matched to it)
                made = Place(piece, number, LetteringFonts.CorelName(font), size, inset, corner, align, paints.FirstOrDefault(p => p.Name == paint));
            });
            Log.Write("lettering: lot number on piece " + piece.Id + ", " + corner + ", replaced " + replaced);
            if (made != null) LetteringPresets.Select(new[] { made });
            if (replaced > 0) ToolDialogs.Info("Lot number", "The piece's old lot number was replaced.");
        }

        /// <summary>The distance from all edges of the piece (one setting for all four sides).</summary>
        internal static double Inset() => Math.Max(0, ToolSettings.Number(InsetKey, DefaultInset));

        private static int Clamp(int i, int n) => Math.Max(0, Math.Min(n - 1, i));

        private static int RemoveOld(Page page, int pieceId)
        {
            int n = 0;
            var old = new List<Shape>();
            try
            {
                foreach (Layer l in page.Layers)
                    foreach (Shape s in l.Shapes)
                        if (ToolKit.GetTag(s, StonePage.LotTag) != null && ToolKit.GetTag(s, PieceOfTag) == pieceId.ToString(CultureInfo.InvariantCulture)) old.Add(s);
            }
            catch { }
            foreach (var s in old)
            {
                try { if (!s.Locked) { s.Delete(); n++; } } catch { }
            }
            return n;
        }

        /// <summary>Makes the lot number text (inside the undo step, inches).</summary>
        private static Shape Place(StonePiece piece, string number, string font, double capHeight, double inset, string corner, string align, Paint paint)
        {
            Layer layer = null;
            try { layer = piece.Shape.Layer; } catch { }
            if (layer == null || LetteringPresets.LayerLocked(piece.Shape)) layer = ToolKit.Doc.ActiveLayer;
            var b = piece.Box;
            bool right = corner.EndsWith("right", StringComparison.OrdinalIgnoreCase);
            bool top = corner.StartsWith("Top", StringComparison.OrdinalIgnoreCase);
            // the alignment is how the number's lines line up with each other (paragraph alignment); the number itself
            // always sits inside the corner, the inset from both edges
            string side = align == "Toward the corner" ? (right ? "Right" : "Left") : align;
            var lineUp = side == "Right" ? cdrAlignment.cdrRightAlignment : side == "Center" ? cdrAlignment.cdrCenterAlignment : cdrAlignment.cdrLeftAlignment;
            var t = layer.CreateArtisticText(b.L, b.B, number, Font: font, Size: (float)Math.Max(1, capHeight / 0.7 * 72.0), Alignment: lineUp);
            ToolKit.SetTag(t, StonePage.LotTag, "1");
            ToolKit.SetTag(t, PieceOfTag, piece.Id.ToString(CultureInfo.InvariantCulture));
            try { t.Name = "Lot number"; } catch { }

            // true letter height
            double h = TextGeometry.MeasureCap(t, "H");
            if (h > 1e-6 && Math.Abs(capHeight / h - 1) > 1e-4) t.StretchEx(t.CenterX, t.CenterY, capHeight / h, capHeight / h, true);

            // in the corner: a right corner puts the number's right edge the inset from the right edge, a left corner
            // its left edge the inset from the left edge (whatever the alignment), so it never runs off the piece
            double w = t.SizeWidth, hh = t.SizeHeight;
            double left = right ? b.R - inset - w : b.L + inset;
            double bottom = top ? b.T - inset - hh : b.B + inset;
            t.LeftX = left;
            t.BottomY = bottom;

            if (paint != null)
            {
                var c = new Color();
                c.RGBAssign(paint.R, paint.G, paint.B);
                t.Fill.ApplyUniformFill(c);
            }
            else t.Fill.ApplyUniformFill(ToolKit.Gray(FillsFinish.K(GraniteFinish.Lettering)));
            try { t.Outline.SetNoOutline(); } catch { }
            return t;
        }
    }
}
