using System;
using System.Collections.Generic;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The paint on each piece, for the quote note's "paint" section (owner, 2026-12-08: "one field per paint colour with the
    /// total square inches it covers on that piece"; docs\Pricing-Docker-Plan.md E4.2). This is a contract between two jobs:
    /// the emblem paint work (branch "emblems") sets <see cref="Source"/>; the pricing work (Pricing\QuoteNote.cs) only reads
    /// it, inside a try/catch. When Source is null, or gives nothing for a piece, the note has no paint section for it.
    /// </summary>
    internal static class PaintCount
    {
        /// <summary>The paint uses of one piece, by its key (<see cref="Key"/>); null or empty when it has none.</summary>
        internal static Func<string /*pieceKey*/, IList<PaintUse>> Source;

        /// <summary>A piece's key: the stone's id and the piece's part id (SbArt.PartIds: the part's id, else "main", else "#i").</summary>
        internal static string Key(string stoneId, string partId) => (stoneId ?? "").Trim() + "|" + (partId ?? "").Trim();
    }

    /// <summary>One paint colour on one piece and the square inches it covers.</summary>
    internal sealed class PaintUse
    {
        public string Paint;
        public double SquareInches;
    }
}
