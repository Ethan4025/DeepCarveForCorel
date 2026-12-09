using System;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The DeepCarve site's price formulas, exactly as DeepCarve's Calculation_Formulas.pdf (February 26, 2026) gives them,
    /// and as docs\QuoteIntegration-2026-12-07.md section 6 found them on the site. Pure sums: no calls, no settings.
    /// Checked by SbQuoteSelfTest with the PDF's worked examples (tools\check-build.ps1).
    ///
    /// These are the price book parts only (the granite unit price per size bracket, the finish rate, the service price).
    /// The shop's own fixed parts of an item type formula and the shop's markup are NOT here: their stored form was not
    /// read on the site (QuoteIntegration section 11, owner questions 1 and 2). The site's full price comes back when the
    /// stone is sent to a quote (SbQuote).
    /// </summary>
    internal static class SbSiteFormulas
    {
        /// <summary>Dollars to cents, halves away from zero ($90.625 is $90.63, as the PDF shows).</summary>
        public static double Money(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        /// <summary>How an item type's granite is priced (PDF section 1).</summary>
        public enum GraniteKind { None, AreaLengthWidth, AreaLengthHeight, Linear }

        /// <summary>
        /// By DeepCarve's item type name: Base, Bevel, Flush by length x width; Tablet, Bench Top, Bench Legs, Bench Pedestal
        /// by length x height; Slant by length. Custom (typed by hand), Pet Marker, VA Marker and any other: None.
        /// </summary>
        public static GraniteKind KindOf(string itemType)
        {
            switch ((itemType ?? "").Trim().ToLowerInvariant())
            {
                case "base": case "bevel": case "flush": return GraniteKind.AreaLengthWidth;
                case "tablet": case "bench top": case "bench legs": case "bench pedestal": return GraniteKind.AreaLengthHeight;
                case "slant": return GraniteKind.Linear;
                default: return GraniteKind.None;
            }
        }

        /// <summary>
        /// PDF 1.1-1.3: (Length x Width / 144) x UnitPrice, (Length x Height / 144) x UnitPrice, or (Length / 12) x UnitPrice.
        /// Sizes in inches as the site's fields hold them. Null for an item type the formulas do not price.
        /// </summary>
        public static double? Granite(string itemType, double length, double width, double height, double unitPrice)
        {
            switch (KindOf(itemType))
            {
                case GraniteKind.AreaLengthWidth: return Money(length * width / 144.0 * unitPrice);
                case GraniteKind.AreaLengthHeight: return Money(length * height / 144.0 * unitPrice);
                case GraniteKind.Linear: return Money(length / 12.0 * unitPrice);
                default: return null;
            }
        }

        /// <summary>
        /// The same formula from the builder's sizes: the face priced is the length times the size that is not the item
        /// type's thickness (its size bracket). A tablet's thickness is its width, so length x height; a base's thickness is
        /// its height, so length x width (the PDF's rule for both). A slant is priced by its length only.
        /// </summary>
        public static double? GraniteFromBuilder(string itemType, string thicknessAxis, double length, double width, double height, double unitPrice)
        {
            var kind = KindOf(itemType);
            if (kind == GraniteKind.None) return null;
            if (kind == GraniteKind.Linear) return Money(length / 12.0 * unitPrice);
            var axis = (thicknessAxis ?? "").Trim().ToLowerInvariant();
            double other = axis == "width" ? height : axis == "height" ? width : kind == GraniteKind.AreaLengthWidth ? width : height;
            return Money(length * other / 144.0 * unitPrice);
        }

        /// <summary>PDF 2.1, square foot finishing: the same face as the granite, times the finish rate.</summary>
        public static double? FinishSquareFoot(string itemType, double length, double width, double height, double rate)
        {
            var kind = KindOf(itemType);
            // the PDF prices Slant and Custom finishing by length x height too
            bool lengthWidth = kind == GraniteKind.AreaLengthWidth;
            var t = (itemType ?? "").Trim().ToLowerInvariant();
            if (kind == GraniteKind.None && t != "custom") return null;
            return Money(length * (lengthWidth ? width : height) / 144.0 * rate);
        }

        /// <summary>
        /// PDF 2.2, linear foot finishing: each chosen side is (its size / 12) x rate, summed. Base, Bevel, Flush and Bench Top
        /// have Front and Back (the length) and Left and Right (the width); Tablet, Bench Legs, Bench Pedestal, Slant and
        /// Custom have Top and Bottom (the length) and Left and Right (the height). <paramref name="lengthSides"/> is how many
        /// of the length sides are chosen (0, 1 or 2), <paramref name="endSides"/> how many of Left and Right.
        /// </summary>
        public static double? FinishLinearFoot(string itemType, double length, double width, double height, int lengthSides, int endSides, double rate)
        {
            var t = (itemType ?? "").Trim().ToLowerInvariant();
            bool frontBack = t == "base" || t == "bevel" || t == "flush" || t == "bench top";
            bool topBottom = t == "tablet" || t == "bench legs" || t == "bench pedestal" || t == "slant" || t == "custom";
            if (!frontBack && !topBottom) return null;
            lengthSides = Math.Max(0, Math.Min(2, lengthSides));
            endSides = Math.Max(0, Math.Min(2, endSides));
            double end = frontBack ? width : height;
            return Money(lengthSides * (length / 12.0 * rate) + endSides * (end / 12.0 * rate));
        }

        /// <summary>One linear run: (inches / 12) x rate (one side of PDF 2.2).</summary>
        public static double LinearRun(double inches, double rate) => Money(inches / 12.0 * rate);

        /// <summary>PDF 2.3 and 2.4, per unit and per instance finishing: the finish price x the quantity.</summary>
        public static double PerUnit(double price, double quantity) => Money(price * quantity);

        /// <summary>PDF 3.2, a price adjustment: minus the amount when the adjustment type says Discount, else plus.</summary>
        public static double Adjustment(string adjustmentType, double amount)
            => (adjustmentType ?? "").IndexOf("discount", StringComparison.OrdinalIgnoreCase) >= 0 ? -Math.Abs(amount) : Math.Abs(amount);
    }
}
