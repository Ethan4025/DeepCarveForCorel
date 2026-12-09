using System;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The one rule for what a top-level shape is for granite pieces (B1/E1, 2026-12-06). Piece snapping (Pieces), the
    /// per-piece fills (FillsPerPiece), the piece survey (PieceSurvey: letter count, proof info), Check lettering's
    /// placement (LetteringPlace) and the DeepCarve window (WindowRead) all ask here, so they always agree.
    ///
    /// The piece tag (<see cref="Pieces.PieceTag"/>): "1" or a JSON piece tag ("{...}") marks a granite piece by hand,
    /// "0" marks "not a piece". Without a mark: a Shape Builder part is a piece (its stone preview takes no part at
    /// all), a shape with granite on it is a piece, and so is a group whose granite part covers at least half of it (an
    /// inserted vase); anything else is not.
    /// </summary>
    internal static class PieceKinds
    {
        /// <summary>The mark says "granite piece": "1", or a JSON piece tag.</summary>
        public static bool IsMarked(string mark)
            => mark == "1" || (mark != null && mark.TrimStart().StartsWith("{", StringComparison.Ordinal));

        /// <summary>The shape is marked "granite piece" by hand ("1" or a JSON piece tag).</summary>
        public static bool IsMarked(Shape s) => IsMarked(ToolKit.GetTag(s, Pieces.PieceTag));

        /// <summary>The mark says "not a piece".</summary>
        public static bool IsNotPiece(string mark) => mark == "0";

        /// <summary>The shape is marked "not a piece" by hand.</summary>
        public static bool IsNotPiece(Shape s) => IsNotPiece(ToolKit.GetTag(s, Pieces.PieceTag));

        /// <summary>What a top-level shape is; null when it takes no part at all (a Shape Builder stone preview).</summary>
        public static PieceKind? KindOf(Shape s)
        {
            var mark = ToolKit.GetTag(s, Pieces.PieceTag);
            if (IsMarked(mark)) return PieceKind.Marked;
            if (IsNotPiece(mark)) return PieceKind.NotPiece;
            var built = ShapesBuilder.Read(s);
            if (built != null) return built.Preview ? (PieceKind?)null : PieceKind.Builder;
            if (HasGranite(s)) return PieceKind.Granite;
            // a group (e.g. an inserted vase) whose granite part makes up at least half of it
            try
            {
                if (s.Type == cdrShapeType.cdrGroupShape)
                {
                    var area = Area(s);
                    foreach (Shape c in s.Shapes)
                        if (HasGranite(c) && Area(c) >= area * 0.5) return PieceKind.Granite;
                }
            }
            catch { }
            return PieceKind.Other;
        }

        /// <summary>The shape has DeepCarve's granite tag.</summary>
        public static bool HasGranite(Shape s) => ToolKit.GetTag(s, FillsGranite.TagName) != null;

        private static double Area(Shape s)
        {
            s.GetBoundingBox(out _, out _, out double w, out double h);
            return w * h;
        }
    }
}
