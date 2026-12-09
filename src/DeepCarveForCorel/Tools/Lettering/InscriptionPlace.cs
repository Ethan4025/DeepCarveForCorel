using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Connection;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Place inscription (the DeepCarve Orders docker, an order's Inscription box): puts one order's inscription
    /// (Connection\OrderInscription.cs) into the drawing as DeepCarve lettering, the way the Family name, Names and dates
    /// and Epitaph tools make it (LetteringRoleTools.Make: the shop's role fonts and letter heights from Settings &gt;
    /// Lettering, the DeepCarveLetterRole tag, the shop's color table). Rows from the top: the family name, epitaphs
    /// placed "Top", the people side by side (each as three texts in its own column: the first name, the last name, and
    /// date 1 over date 2, owner Q16 2026-12-07, until the Library templates exist), the wedding date lines, the other epitaphs;
    /// centered on the selected stone (or panel) or, with nothing selected, on the page; an epitaph placed "Bottom" is
    /// centered at the bottom. Each text is tagged DeepCarveInscription = the order number; when this order's tagged
    /// lettering is already there, it asks before placing a second copy. One undo step, "Place inscription". New text
    /// only: nothing in the drawing is changed or removed.
    /// </summary>
    internal static class InscriptionPlace
    {
        internal const string UndoName = "Place inscription";
        /// <summary>On each text Place inscription makes: the order number it came from (ToolKit's tag list). Lettering
        /// placed before 2026-12-07 (day) has no tag and is not found by <see cref="AlreadyPlaced"/>.</summary>
        internal const string OrderTag = "DeepCarveInscription";

        /// <summary>Places the plan; returns plain words for the person. Throws ToolStop with plain words when it can't.
        /// <paramref name="placed"/> is false when the person chose not to place it again (nothing changed).</summary>
        public static string Place(InscriptionPlan plan, out bool placed)
        {
            // a DeepCarve tool at work for the whole of it, the "Place inscription again?" question included: face links,
            // the DeepCarve window and its refresh wait (they could replace the stone held in the selection while the
            // question is open). The caller's busy check (WebBridge) runs before this.
            using (ToolCatalog.BeginActive()) return PlaceCore(plan, out placed);
        }

        private static string PlaceCore(InscriptionPlan plan, out bool placed)
        {
            placed = false;
            if (plan == null || !plan.HasInscription)
                throw new ToolStop("This order has no inscription on DeepCarve yet: no names, dates, wedding date or epitaph.");
            if (ToolKit.App == null) throw new ToolStop("CorelDRAW is not available to DeepCarve yet.");
            Document doc = null;
            try { doc = ToolKit.App.ActiveDocument; } catch { }
            if (doc == null) throw new ToolStop("Open the order's drawing first (the drawing button at the top of the order).");

            var sel = ToolKit.Selection(0);
            if (sel != null && sel.Count > 0 && ToolKit.Look(d => LetteringRoleTools.HoldsLettering(sel)))
                throw new ToolStop("The selection holds lettering. Select only the stone or panel the inscription goes on, or nothing for the middle of the page.");
            var spot = sel != null && sel.Count > 0 ? sel : null;

            var blocks = Blocks(plan);
            LetteringRoleTools.NeedFonts(blocks.SelectMany(b => b.Roles).Select(LetteringRoleTools.FontFor));

            // placed before (tagged with this order): ask first; the safe answer first, Cancel or closing = nothing
            var order = (plan.OrderId ?? "").Trim();
            int before = order.Length == 0 ? 0 : ToolKit.Look(d => AlreadyPlaced(d, order, spot));
            if (before > 0)
            {
                int pick = ToolDialogs.Choose("Place inscription again?",
                    "The inscription of order " + order + " is already " + (spot != null ? "on the selected stone" : "on this page") +
                    " (" + ToolKit.Count(before, "text") + " placed by Place inscription). Placing it again makes a second copy.",
                    "Leave it", "Place another copy");
                if (!PlaceAgain(pick))
                    return "Not placed: the inscription of order " + order + " is already " + (spot != null ? "on the selected stone." : "on this page.");
            }

            var made = ToolKit.Run(UndoName, d =>
            {
                var shapes = new List<Shape>();
                foreach (var b in blocks)
                {
                    b.Shape = LetteringRoleTools.Make(d, b.Role, b.Lines, b.Roles, spot);
                    if (b.Shape == null) continue;
                    if (order.Length > 0) ToolKit.SetTag(b.Shape, OrderTag, order);   // in the same undo step
                    shapes.Add(b.Shape);
                }
                Arrange(d, blocks, spot);
                EngravingByColor.Apply(shapes);         // the shop's color table: the cut type of the new texts' color
                return shapes;
            });
            Log.Write("inscription: placed " + made.Count + " texts (" + plan.People.Count + " people)");
            if (made.Count > 0) LetteringPresets.Select(made);
            placed = made.Count > 0;
            return "Inscription placed: " + ToolKit.Count(made.Count, "text") + (spot != null ? " on the selected stone." : " in the middle of the page.") +
                   " Edit > Undo (Ctrl+Z) takes it off in one step.";
        }

        /// <summary>One text to make: its rows place, its lines and each line's role.</summary>
        internal sealed class Block
        {
            public int Row;                        // the row from the top: family name, epitaphs "Top", people (first names, last names, dates), wedding lines, other epitaphs
            public int Person = -1;                // a person's text: the person's column, left to right (-1: not a person's)
            public bool AtBottom;                  // an epitaph "Bottom": centered at the bottom of the stone or page
            public LetterRole Role;
            public List<string> Lines;
            public List<LetterRole> Roles;
            public Shape Shape;
        }

        /// <summary>The answer to "Place inscription again?": only "Place another copy" (1) places; "Leave it" (0),
        /// Cancel or closing (-1) place nothing.</summary>
        internal static bool PlaceAgain(int pick) => pick == 1;

        /// <summary>Where an epitaph goes, from its "placement" on the order.</summary>
        internal enum EpitaphSpot { Below, Above, Bottom }

        /// <summary>"Top" = above the names (under the family name); "Bottom" = centered at the bottom of the stone or
        /// page; anything else (none, Left, Right, the shop's own words) = below the names, after the wedding lines.</summary>
        internal static EpitaphSpot SpotOf(string placement)
        {
            var p = (placement ?? "").Trim().ToLowerInvariant();
            return p == "top" ? EpitaphSpot.Above : p == "bottom" ? EpitaphSpot.Bottom : EpitaphSpot.Below;
        }

        /// <summary>The texts of a plan, top to bottom (no CorelDRAW needed: also used by the self-test). Rows from the
        /// top: the family name, the epitaphs placed "Top", the people side by side (a row of first names, a row of last
        /// names, a row of dates), the wedding lines, the other
        /// epitaphs; then the epitaphs placed "Bottom" (AtBottom).</summary>
        internal static List<Block> Blocks(InscriptionPlan plan)
        {
            var list = new List<Block>();
            int row = 0;
            if (!string.IsNullOrWhiteSpace(plan.FamilyName))
                list.Add(new Block { Row = row++, Role = LetterRole.FamilyName, Lines = new List<string> { plan.FamilyName }, Roles = new List<LetterRole> { LetterRole.FamilyName } });

            var epitaphs = plan.Epitaphs.Select((e, i) => new
            {
                Lines = (e ?? "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(),
                Spot = SpotOf(i < plan.EpitaphPlacements.Count ? plan.EpitaphPlacements[i] : null)
            }).Where(x => x.Lines.Count > 0).ToList();
            void AddEpitaphs(EpitaphSpot spot)
            {
                foreach (var e in epitaphs.Where(x => x.Spot == spot))
                    list.Add(new Block { Row = row++, AtBottom = spot == EpitaphSpot.Bottom, Role = LetterRole.Epitaph, Lines = e.Lines,
                                         Roles = e.Lines.Select(x => LetterRole.Epitaph).ToList() });
            }

            AddEpitaphs(EpitaphSpot.Above);
            // each person: three separate texts in the person's column (owner Q16, 2026-12-07, until the Library templates
            // exist): the first name, the last name, and date 1 over date 2 (one text, two lines). All the first names make
            // one row, the last names the next, the dates the next; a row nobody has is left out.
            var people = Ordered(plan.People).Select(TextsOf).Where(t => t.Any(x => x != null)).ToList();
            for (int part = 0; part < 3; part++)
            {
                bool any = false;
                for (int i = 0; i < people.Count; i++)
                {
                    var lines = people[i][part];
                    if (lines == null) continue;
                    var role = part == 2 ? LetterRole.Dates : LetterRole.Names;
                    list.Add(new Block { Row = row, Person = i, Role = role, Lines = lines, Roles = lines.Select(x => role).ToList() });
                    any = true;
                }
                if (any) row++;
            }
            foreach (var w in plan.Weddings)
                list.Add(new Block { Row = row++, Role = LetterRole.Names, Lines = new List<string> { w }, Roles = new List<LetterRole> { LetterRole.Dates } });
            AddEpitaphs(EpitaphSpot.Below);
            AddEpitaphs(EpitaphSpot.Bottom);
            return list;
        }

        /// <summary>
        /// A person's three texts, each a list of lines or null: [0] the first name, [1] the last name, [2] date 1 over
        /// date 2 (a living person: date 1 alone; no date of birth: the date of death alone). A person made without the
        /// separate parts (First, Last, Date1 and Date2 all empty) gets the name line as the first text and the dates line
        /// as the dates text.
        /// </summary>
        internal static List<string>[] TextsOf(InscriptionPerson p)
        {
            List<string> One(string s) => string.IsNullOrWhiteSpace(s) ? null : new List<string> { s.Trim() };
            bool parts = !string.IsNullOrWhiteSpace(p.First) || !string.IsNullOrWhiteSpace(p.Last)
                      || !string.IsNullOrWhiteSpace(p.Date1) || !string.IsNullOrWhiteSpace(p.Date2);
            if (!parts) return new[] { One(p.Name), null, One(p.Dates) };
            var dates = new[] { p.Date1, p.Date2 }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList();
            return new[] { One(p.First), One(p.Last), dates.Count == 0 ? null : dates };
        }

        /// <summary>
        /// The top of each row (inches, y up) in a space from <paramref name="bottom"/>, <paramref name="height"/> high.
        /// Rows not at the bottom are stacked <paramref name="rowGap"/> apart and centered; rows at the bottom are
        /// stacked from <paramref name="margin"/> above the bottom edge, and the others are then centered in the space
        /// left above them. When that space is too small, every row is stacked and centered together, as with none
        /// at the bottom (nothing overlaps).
        /// </summary>
        internal static double[] RowTops(double bottom, double height, IList<double> heights, IList<bool> atBottom, double rowGap, double margin)
        {
            int n = heights.Count;
            var tops = new double[n];
            if (n == 0) return tops;
            double Stack(IEnumerable<int> rows) { var r = rows.ToList(); return r.Sum(i => heights[i]) + rowGap * Math.Max(0, r.Count - 1); }
            var main = Enumerable.Range(0, n).Where(i => !atBottom[i]).ToList();
            var low = Enumerable.Range(0, n).Where(i => atBottom[i]).ToList();
            double mainH = Stack(main), lowH = Stack(low);
            double lowTop = bottom + margin + lowH, roof = bottom + height;
            bool apart = low.Count > 0 && (main.Count == 0 || mainH <= roof - (lowTop + rowGap));
            if (!apart)
            {
                double top = bottom + height / 2 + Stack(Enumerable.Range(0, n)) / 2;
                foreach (var i in main.Concat(low)) { tops[i] = top; top -= heights[i] + rowGap; }
                return tops;
            }
            double at = main.Count == 0 ? 0 : (roof + lowTop + rowGap) / 2 + mainH / 2;
            foreach (var i in main) { tops[i] = at; at -= heights[i] + rowGap; }
            at = lowTop;
            foreach (var i in low) { tops[i] = at; at -= heights[i] + rowGap; }
            return tops;
        }

        /// <summary>
        /// How many texts on the page carry <see cref="OrderTag"/> for this order: on the stone (their middle inside its
        /// box) when one is selected, else anywhere on the active page. Reads only (inside ToolKit.Look, inches).
        /// </summary>
        internal static int AlreadyPlaced(Document d, string order, ShapeRange spot)
        {
            int count = 0;
            try
            {
                Page page = d.ActivePage;
                if (page == null) return 0;
                double sx = 0, sy = 0, sw = 0, sh = 0;
                if (spot != null) spot.GetBoundingBox(out sx, out sy, out sw, out sh);
                foreach (Shape s in page.FindShapes())
                {
                    try
                    {
                        if (!string.Equals(ToolKit.GetTag(s, OrderTag), order, StringComparison.OrdinalIgnoreCase)) continue;
                        if (spot != null)
                        {
                            double cx = s.CenterX, cy = s.CenterY;
                            if (cx < sx || cx > sx + sw || cy < sy || cy > sy + sh) continue;
                        }
                        count++;
                    }
                    catch { }
                }
            }
            catch { }
            return count;
        }

        /// <summary>The people left to right: the order's "left" first and "right" last; otherwise as the order lists them.</summary>
        internal static List<InscriptionPerson> Ordered(IEnumerable<InscriptionPerson> people)
        {
            int Rank(InscriptionPerson p) => p.Placement == "left" ? 0 : p.Placement == "right" ? 2 : 1;
            return people.Select((p, i) => new { p, i }).OrderBy(x => Rank(x.p)).ThenBy(x => x.i).Select(x => x.p).ToList();
        }

        /// <summary>
        /// The middles of side-by-side texts of the given widths in a space from <paramref name="left"/>, <paramref name="width"/>
        /// wide: equal columns when every text fits its column, else packed with <paramref name="gap"/> between them and
        /// centered on the space.
        /// </summary>
        internal static double[] Columns(double left, double width, IList<double> widths, double gap)
        {
            int n = widths.Count;
            var x = new double[n];
            if (n == 0) return x;
            double col = width / n;
            if (width > 0 && widths.All(w => w <= col * 0.9))
            {
                for (int i = 0; i < n; i++) x[i] = left + col * (i + 0.5);
                return x;
            }
            double total = widths.Sum() + gap * (n - 1), at = left + width / 2 - total / 2;
            for (int i = 0; i < n; i++) { x[i] = at + widths[i] / 2; at += widths[i] + gap; }
            return x;
        }

        /// <summary>Moves the made texts into their rows, the whole centered on the spot or the page (inches, inside the undo step).</summary>
        private static void Arrange(Document d, List<Block> blocks, ShapeRange spot)
        {
            double sx, sy, sw, sh;
            if (spot != null) spot.GetBoundingBox(out sx, out sy, out sw, out sh);
            else
            {
                var page = d.ActivePage;
                sw = page.SizeWidth; sh = page.SizeHeight;
                sx = page.CenterX - sw / 2; sy = page.CenterY - sh / 2;
            }
            double cx = sx + sw / 2;
            double namesHeight = LetteringRoleTools.HeightFor(LetterRole.Names);
            double rowGap = Math.Max(0.25, 0.6 * namesHeight), sideGap = Math.Max(1, 2 * namesHeight);

            var rows = blocks.Where(b => b.Shape != null).GroupBy(b => b.Row).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();
            var heights = rows.Select(r => r.Max(b => b.Shape.SizeHeight)).ToList();
            double margin = Math.Min(Math.Max(0.5, 2 * rowGap), sh / 6);   // an epitaph "Bottom" sits this far above the bottom edge
            var tops = RowTops(sy, sh, heights, rows.Select(r => r[0].AtBottom).ToList(), rowGap, margin);

            // the people's columns are shared by their first name, last name and dates rows: each column as wide as the
            // person's widest text
            var cols = blocks.Where(b => b.Shape != null && b.Person >= 0).GroupBy(b => b.Person).OrderBy(g => g.Key).ToList();
            var colX = new Dictionary<int, double>();
            if (cols.Count == 1) colX[cols[0].Key] = cx;
            else if (cols.Count > 1)
            {
                var px = Columns(sx, sw, cols.Select(g => g.Max(b => b.Shape.SizeWidth)).ToList(), sideGap);
                for (int i = 0; i < cols.Count; i++) colX[cols[i].Key] = px[i];
            }

            for (int r = 0; r < rows.Count; r++)
            {
                var row = rows[r];
                var xs = Columns(sx, sw, row.Select(b => b.Shape.SizeWidth).ToList(), sideGap);
                for (int i = 0; i < row.Count; i++)
                {
                    var s = row[i].Shape;
                    s.CenterX = row[i].Person >= 0 && colX.TryGetValue(row[i].Person, out var colCx) ? colCx : row.Count == 1 ? cx : xs[i];
                    s.CenterY = tops[r] - s.SizeHeight / 2;       // the row's texts line up at the top
                }
            }
        }
    }
}
