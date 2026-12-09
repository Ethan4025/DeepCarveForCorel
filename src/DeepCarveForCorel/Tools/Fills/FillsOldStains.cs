using System;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The stain colors of drawings made before 2026-12-05 (the "stain" field of the DeepCarveGranite tag). Stains are no
    /// longer offered: the Paint colors (<see cref="FillsPaints"/>, the Finishes &amp; colors tab and the Granite drop-down) replaced
    /// them. This list is only read, so old drawings still open and work:
    ///   a stain that was a plain gray (Black, Dark Gray, Gray, Light Gray, White) stays that plain gray;
    ///   a colored stain or a leaf becomes the matching paint color when the granite is put on again or brought back
    ///   (Blue → Lithichrome Blue, Gold → metallic Gold, Gold Leaf → Gold leaf...);
    ///   a name not on the list is left as it is.
    /// Shapes an old drawing filled with the old Gold Leaf / Silver Leaf pictures (Documents\DeepCarve\Library\Stains)
    /// keep them until the granite is put on again.
    /// </summary>
    internal static class FillsOldStains
    {
        private sealed class Old
        {
            public string Name;
            public int K;
            /// <summary>The paint color it becomes (FillsPaints name), or null for a plain gray.</summary>
            public string Paint;
        }

        private static readonly Old[] All =
        {
            new Old { Name = "Black", K = 100 },
            new Old { Name = "Dark Gray", K = 80 },
            new Old { Name = "Gray", K = 50 },
            new Old { Name = "Light Gray", K = 25 },
            new Old { Name = "White", K = 0 },
            new Old { Name = "Dark Brown", Paint = "Dark Brown" },
            new Old { Name = "Blue", Paint = "Blue" },
            new Old { Name = "Light Blue", Paint = "Light Blue" },
            new Old { Name = "Dark Green", Paint = "Dark Green" },
            new Old { Name = "Gold", Paint = "Gold" },
            new Old { Name = "Red", Paint = "Red" },
            new Old { Name = "Pink", Paint = "Pink" },
            new Old { Name = "Gold Leaf", Paint = "Gold leaf" },
            new Old { Name = "Silver Leaf", Paint = "Silver leaf" },
        };

        private static Old Find(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            return All.FirstOrDefault(s => s.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The paint color an old colored stain or leaf becomes, or null (no stain, a plain-gray stain, or a name not on the list).</summary>
        public static PaintColor PaintFor(string stain)
        {
            var o = Find(stain);
            if (o?.Paint != null) return FillsPaints.Find(o.Paint);
            // a paint name kept in the field (never written by DeepCarve, but harmless)
            return o == null ? FillsPaints.Find(stain) : null;
        }

        /// <summary>The gray (K) of an old plain-gray stain (Black 100, Dark Gray 80, Gray 50, Light Gray 25, White 0), or null.</summary>
        public static int? PlainK(string stain)
        {
            var o = Find(stain);
            return o != null && o.Paint == null ? o.K : (int?)null;
        }
    }
}
