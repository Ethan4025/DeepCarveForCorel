using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel
{
    /// <summary>
    /// Page-wide reads for the Role tab (fonts used, letters by role), cached per page and marked stale by shape changes,
    /// new and deleted shapes and DeepCarve tools (WindowWatch calls <see cref="Stale"/>). Never read on a selection change.
    /// </summary>
    internal static class WindowPageCache
    {
        internal sealed class Entry
        {
            public int PageId;
            public int Families;
            public List<KeyValuePair<string, int>> RoleLetters = new List<KeyValuePair<string, int>>();
        }

        private static Entry _cached;
        private static bool? _gray;
        private static int _grayDoc = -1;

        // the granite stones of a page, as plain boxes (no CorelDRAW shape is kept), for raised letters
        private sealed class Stone { public int Id; public double L, R, B, T, Area; public string Key; }
        private static List<Stone> _stones;
        private static int _stonesPage = -1;

        public static void Stale() { _cached = null; _gray = null; _stones = null; }

        /// <summary>A shape was moved or resized: the stones' boxes may be out of date (the Role tab's counts are not).</summary>
        public static void StaleStones() { _stones = null; }

        /// <summary>
        /// The name of the granite of the smallest stone under the middle of the letters, or null (WindowQuiet.StoneUnder,
        /// with the page's stones read once until a shape changes, not on every click).
        /// </summary>
        public static string StoneUnder(Shape letters)
        {
            Page page = letters.Page;
            int id = 0;
            try { id = page.Index * 100000 + (ToolKit.App.ActiveDocument?.Index ?? 0); } catch { }
            if (_stones == null || _stonesPage != id)
            {
                var list = new List<Stone>();
                foreach (var st in WindowQuiet.Stones(page))
                {
                    try
                    {
                        var key = FillsGranite.ReadTag(st)?.Key;
                        int sid = 0;
                        try { sid = st.StaticID; } catch { }
                        list.Add(new Stone { Id = sid, L = st.LeftX, R = st.RightX, B = st.BottomY, T = st.TopY, Area = st.SizeWidth * st.SizeHeight, Key = key });
                    }
                    catch { }
                }
                _stones = list;
                _stonesPage = id;
            }
            double cx = letters.CenterX, cy = letters.CenterY;
            int own = 0;
            try { own = letters.StaticID; } catch { }
            Stone best = null;
            foreach (var st in _stones)
            {
                if (st.Id == own && own != 0) continue;
                if (cx < st.L || cx > st.R || cy < st.B || cy > st.T) continue;
                if (best == null || st.Area < best.Area) best = st;
            }
            return best == null ? null : FillsLibrary.Find(best.Key)?.Name;
        }

        /// <summary>
        /// Set Grayscale is on for the drawing (granite pieces grayed, none showing). Walks every shape of the drawing, so it is
        /// cached per drawing until a shape changes (the same Stale as the Role tab's counts), not read on every click.
        /// </summary>
        public static bool Gray(Document d)
        {
            int id = -1;
            try { id = d.Index; } catch { }
            if (_gray != null && _grayDoc == id) return _gray.Value;
            FillsGranite.Count(d, out int showing, out int grayed);
            _grayDoc = id;
            _gray = grayed > 0 && showing == 0;
            return _gray.Value;
        }

        public static Entry For(Page page)
        {
            int id = 0;
            try { id = page.Index * 100000 + (ToolKit.App.ActiveDocument?.Index ?? 0); } catch { }
            if (_cached != null && _cached.PageId == id) return _cached;
            var e = new Entry { PageId = id };
            var families = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var untagged = new List<Shape>();
            try
            {
                foreach (var s in PanelsModel.PageShapes(page))
                {
                    bool text = false;
                    try { text = ToolKit.IsText(s); } catch { }
                    if (!text) continue;
                    try { foreach (var f in LetteringCheck.FontsOf(s)) families.Add(f); } catch { }
                    var r = LetteringRoles.TaggedRole(s);
                    int letters = 0;
                    try { letters = LetteringCount.CountWords(TextGeometry.Words(s)); } catch { }
                    if (r != null) e.RoleLetters.Add(new KeyValuePair<string, int>(LetteringRoles.TagValue(r.Value), letters));
                    else untagged.Add(s);
                }
                // lines with no role tag: the same guess the font sets use (by size and words)
                if (untagged.Count > 0)
                {
                    foreach (var line in LetteringRoles.Guess(untagged))
                    {
                        var v = LetteringRoles.TagValue(line.Role);
                        if (v != null) e.RoleLetters.Add(new KeyValuePair<string, int>(v, LetteringCount.CountWords(line.Words)));
                    }
                }
            }
            catch (Exception ex) { Log.Write("window: page lettering not counted: " + ex.Message); }
            e.Families = families.Count;
            return _cached = e;
        }
    }
}
