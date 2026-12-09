using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    // FillsGranite, part: a template from the shop library comes in gray until a granite is picked.
    internal static partial class FillsGranite
    {
        /// <summary>
        /// Grey until a granite is picked (owner, 2026-12-09): every granite stone part among <paramref name="top"/> (a
        /// finish gray or a granite picture, <see cref="IsStonePart"/>) gets its own finish's gray with the granite pending,
        /// the same way the finish picker leaves a shape when no granite is picked (<see cref="FinishOne"/> with no granite).
        /// A granite click on the shapes afterwards puts the granite on, as it does for any pending piece. Lettering (K100),
        /// white (K0), paint, emblems and other art are left alone. Used on the copy saved to the shop library (so its files
        /// are gray) and again on placing (so a .cdr put in the library folder by hand also comes in gray). Locked parts are
        /// unlocked for the change and locked again. The caller runs it inside its undo step, or on a temporary document.
        /// </summary>
        public static FillsResult MakePending(IEnumerable<Shape> top)
        {
            var tops = (top ?? Enumerable.Empty<Shape>()).Where(s => s != null).ToList();
            var locked = UnlockAll(tops);
            try
            {
                return Each(Parts(tops), "gray until a granite is picked", (s, res) =>
                {
                    if (!CanFill(s) || !IsStonePart(s)) { res.Skipped++; return; }
                    var f = FinishOf(s, ReadTag(s));
                    if (f == null) { res.Skipped++; return; }
                    FinishOne(s, f.Value, null, false, res);
                });
            }
            finally { Relock(locked); }
        }
    }
}
