using System;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The sizing rules of Resize template, as plain math (no CorelDRAW), so the self-test can check them (owner,
    /// 2026-12-09: "when a template is made smaller, emblems keep their size; when larger they grow with the monument").
    /// Boxes are in inches with y going up, as in CorelDRAW: X, Y is the bottom left corner.
    /// </summary>
    internal static class TemplateScale
    {
        /// <summary>How close (inches) a piece's edge must be to the main piece's edge to count as sitting on it or under it.</summary>
        internal const double Touch = 0.05;

        internal struct Box
        {
            public double X, Y, W, H;
            public Box(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
            public double Left => X;
            public double Bottom => Y;
            public double Right => X + W;
            public double Top => Y + H;
            public double CX => X + W / 2;
            public double CY => Y + H / 2;
            public bool Holds(double x, double y) => x >= Left - 1e-9 && x <= Right + 1e-9 && y >= Bottom - 1e-9 && y <= Top + 1e-9;
            public static Box Around(double cx, double cy, double w, double h) => new Box(cx - w / 2, cy - h / 2, w, h);
            public override string ToString() => X.ToString("0.###") + "," + Y.ToString("0.###") + " " + W.ToString("0.###") + "x" + H.ToString("0.###");
        }

        /// <summary>Where a piece lies against the main piece.</summary>
        internal enum Side { Below, Above, Beside }

        /// <summary>
        /// The emblem rule (owner, 2026-12-09): a smaller stone keeps the emblem's size (1), a larger one grows it evenly by
        /// the smaller of the two growths, so it still fits. Wider but shorter (or the other way) keeps the size.
        /// </summary>
        internal static double EmblemFactor(double sx, double sy) => Math.Max(1, Math.Min(sx, sy));

        /// <summary>
        /// The main piece at its new size: the same bottom and the same middle left to right, so it stays standing on its
        /// base and the base under it stays where it is.
        /// </summary>
        internal static Box Main(Box old, double newW, double newH) => new Box(old.CX - newW / 2, old.Bottom, newW, newH);

        /// <summary>Under the main piece (a base), on top of it (a cap), or beside it (a companion part).</summary>
        internal static Side SideOf(Box main, Box piece)
        {
            if (piece.Top <= main.Bottom + Touch) return Side.Below;
            if (piece.Bottom >= main.Top - Touch) return Side.Above;
            return Side.Beside;
        }

        /// <summary>
        /// Another piece (owner, 2026-12-09, Templates-Plan build spec): its width times sx, its height kept, its middle moved
        /// out from the main piece's middle by its old offset times sx, and the same distance as before to the main piece's
        /// bottom (a base, or a piece beside it) or top (a cap). So bases and caps that touched still touch.
        /// </summary>
        internal static Box Piece(Box oldMain, Box newMain, Box piece)
        {
            double sx = oldMain.W > 1e-9 ? newMain.W / oldMain.W : 1;
            double w = piece.W * sx, h = piece.H;
            double cx = newMain.CX + (piece.CX - oldMain.CX) * sx;
            double y;
            switch (SideOf(oldMain, piece))
            {
                case Side.Below: y = newMain.Bottom - (oldMain.Bottom - piece.Top) - h; break;
                case Side.Above: y = newMain.Top + (piece.Bottom - oldMain.Top); break;
                default: y = newMain.Bottom + (piece.Bottom - oldMain.Bottom); break;
            }
            return new Box(cx - w / 2, y, w, h);
        }

        /// <summary>
        /// A point that rides on a piece (the middle of lettering, an emblem, art): moved out from the piece's new middle by
        /// its old offset times the piece's own growth (width, height). For the main piece that is (sx, sy); for a base,
        /// whose height is kept, it is (sx, 1), so lettering on a base stays on the base.
        /// </summary>
        internal static (double X, double Y) Move(Box oldHost, Box newHost, double x, double y)
        {
            double fx = oldHost.W > 1e-9 ? newHost.W / oldHost.W : 1;
            double fy = oldHost.H > 1e-9 ? newHost.H / oldHost.H : 1;
            return (newHost.CX + (x - oldHost.CX) * fx, newHost.CY + (y - oldHost.CY) * fy);
        }

        /// <summary>True when <paramref name="inner"/> no longer fits inside <paramref name="host"/> (a small slack).</summary>
        internal static bool SticksOut(Box host, Box inner, double slack = 0.01)
            => inner.Left < host.Left - slack || inner.Right > host.Right + slack || inner.Bottom < host.Bottom - slack || inner.Top > host.Top + slack;
    }
}
