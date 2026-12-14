using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// End bands that wrap onto the front and back, worked out in pure C# (docs\BandBuilder-Plan.md, B4 "Wrap" and B5 step 8;
    /// 2026-12-14). No CorelDRAW calls: <see cref="BandWrap"/> reads the face pages and draws what this lays out, and
    /// <see cref="BandRingSelfTest"/> checks it.
    ///
    /// Owner, 2026-12-14 (answers to the plan): "Part way" keeps a distance onto the front and onto the back; "All the way"
    /// runs "from the end across the front, round the other end and across the back, a closed ring round the tablet". The
    /// band is designed once as one run round the stone (BandGeometry.Unroll), so the pattern flows round the corners with
    /// no break; each face page gets its own piece, cut to that face's outline, and every piece keeps the same record (the
    /// same id, the same wrap) plus which page borders it carries on across (<see cref="BandRecord.Open"/>).
    /// Pattern finish and fitting stay per-band choices, as for any band.
    /// </summary>
    internal static class BandRing
    {
        // ------------------------------------------------------------------ face keys

        /// <summary>A face key "&lt;part&gt;.&lt;face&gt;" split at its first dot ("main.right" -> "main", "right"); nulls when it
        /// has no dot.</summary>
        internal static (string Part, string Local) Split(string key)
        {
            if (string.IsNullOrEmpty(key)) return (null, null);
            int dot = key.IndexOf('.');
            if (dot <= 0 || dot == key.Length - 1) return (null, null);
            return (key.Substring(0, dot), key.Substring(dot + 1));
        }

        /// <summary>True for an end face of a tablet's part ("main.right", "p2.left"): the face pages a band can wrap from.</summary>
        internal static bool IsEnd(string key)
        {
            var local = Split(key).Local;
            return local == "right" || local == "left";
        }

        /// <summary>
        /// True when <paramref name="key"/> is the upright edge strip between the faces <paramref name="a"/> and
        /// <paramref name="b"/> of <paramref name="part"/>: the Shape Builder names an edge "e_" and the faces it joins, "~"
        /// between them (sb-app.js 'e_' + ed.id, ed.id "front~right"), in either order. A segment page ("#2") is not the
        /// whole edge and is never a face of the ring.
        /// </summary>
        internal static bool IsEdgeBetween(string key, string part, string a, string b)
        {
            var (p, local) = Split(key);
            if (p != part || local == null || !local.StartsWith("e_", StringComparison.Ordinal) || local.Contains("#")) return false;
            var faces = local.Substring(2).Split('~');
            return faces.Length == 2 && ((faces[0] == a && faces[1] == b) || (faces[0] == b && faces[1] == a));
        }

        /// <summary>The broad faces round a tablet, in ring order (the turn rules of sb-flatten.js, BandGeometry.RingFace).</summary>
        internal static readonly string[] Sides = { "front", "right", "back", "left" };

        /// <summary>
        /// How far onto the face before the end and the face after it, in ring order (BandGeometry.Unroll's onBefore and
        /// onAfter), from the window's "on to the front" and "on to the back": a right end has the front before it, a left
        /// end the back.
        /// </summary>
        internal static (double Before, double After) Distances(string endKey, double front, double back) =>
            Split(endKey).Local == "left" ? (back, front) : (front, back);

        // ------------------------------------------------------------------ what is read from the face pages

        /// <summary>One face page round the stone, as BandWrap reads it.</summary>
        internal sealed class Face
        {
            public string Key;
            /// <summary>The face's name for messages ("Right End", "Back").</summary>
            public string Label;
            /// <summary>Its size (inches): the face page's face, x from its left edge, y up from the stone's bottom.</summary>
            public double W, H;
            /// <summary>The face is Rock Pitch (its page mark's finish): a band is never blasted onto it.</summary>
            public bool Rock;
            /// <summary>The face outline in the same frame (x from the face's left edge, y up from its bottom).</summary>
            public ShapesLine Outline;
        }

        /// <summary>The face pages of one part of the stone, and the end the band is made from.</summary>
        internal sealed class Input
        {
            public string EndKey;
            public readonly List<Face> Faces = new List<Face>();
            public string Part => Split(EndKey).Part;
            public Face Get(string key) => Faces.FirstOrDefault(f => f.Key == key);
        }

        /// <summary>
        /// The ring round the part (front, right end, back, left end, with an upright edge strip page between two faces when
        /// there is one), from its face pages. A broad face with no page takes its opposite's width (a tablet's two ends are
        /// alike, and its front and back), and is listed in <paramref name="missing"/>: only a band that goes on to it is
        /// refused (<see cref="Lay"/>). Null when a face and its opposite both have no page.
        /// </summary>
        internal static List<BandGeometry.RingFace> RingOf(Input inp, out List<string> missing)
        {
            missing = new List<string>();
            if (inp == null || inp.Part == null) return null;
            string part = inp.Part;
            var width = new Dictionary<string, double>();
            foreach (var side in Sides)
            {
                var f = inp.Get(part + "." + side);
                if (f != null && f.W > 0) width[side] = f.W;
            }
            string Opposite(string s) => s == "front" ? "back" : s == "back" ? "front" : s == "right" ? "left" : "right";
            var ring = new List<BandGeometry.RingFace>();
            for (int i = 0; i < Sides.Length; i++)
            {
                var side = Sides[i];
                if (!width.TryGetValue(side, out var w))
                {
                    if (!width.TryGetValue(Opposite(side), out w)) return null;
                    missing.Add(part + "." + side);
                }
                ring.Add(new BandGeometry.RingFace { Key = part + "." + side, Width = w });
                var next = Sides[(i + 1) % Sides.Length];
                var edge = inp.Faces.FirstOrDefault(f => f.W > 0 && IsEdgeBetween(f.Key, part, side, next));
                if (edge != null) ring.Add(new BandGeometry.RingFace { Key = edge.Key, Width = edge.W, Edge = true });
            }
            return ring;
        }

        // ------------------------------------------------------------------ the band laid out round the ring

        /// <summary>One style of the pattern on one face page, maybe only between two page x's (a full ring kept at exact
        /// size: the sections where the ring's two ends meet are cut there, BandGeometry.Tile.CutLo).</summary>
        internal sealed class Run
        {
            public BandModel.StyleRun Style;
            public (double X0, double X1)? Clip;
        }

        /// <summary>The band's piece on one face page, in that face's frame (x from its left edge, y from its bottom).</summary>
        internal sealed class PartLayout
        {
            public BandGeometry.RingPart Part;
            public List<(double X, double Y)> Strip;
            public readonly List<Run> Runs = new List<Run>();
            /// <summary>This piece's own share of the run (inches, along the middle line, T0 to T1).</summary>
            public double Length;
        }

        internal sealed class Layout
        {
            public BandGeometry.RingPlan Plan;
            public BandGeometry.TilePlan Tiles;
            public readonly List<PartLayout> Parts = new List<PartLayout>();
            public string Refusal;
            public string Summary;
            public readonly List<string> Notes = new List<string>();
            /// <summary>The band's running length round every face it covers (inches, along its middle line; counted once,
            /// not once per face page): what the quote prices (owner, 2026-12-14, answer 6: "By length").</summary>
            public double Length;
        }

        /// <summary>How far past an open page border a piece's strip runs, for the face outline to cut it at the arris.</summary>
        internal const double Past = 0.5;

        /// <summary>
        /// A wrapped band laid out round the ring (plan B4 "Wrap (unrolled ring)"): the ring from the face pages
        /// (<see cref="RingOf"/>), unrolled from the end (BandGeometry.Unroll: part way, or the full ring), the tops of the
        /// faces joined round it and offset UPRIGHT (so the heights match at every corner), each face page's strip, and the
        /// sections fitted to the whole run (or round the closed ring) and bent along it, split per face page. Refused, in
        /// plain words, when a face the band goes on has no page or is Rock Pitch (plan part A: "the tool says so and asks
        /// you to make the ends polished or sawn first in the Shape Builder"). Never throws.
        /// </summary>
        internal static Layout Lay(Input inp, BandRecord rec, BandGeometry.Art section, BandGeometry.Art centre)
        {
            var lay = new Layout();
            try { LayIn(lay, inp, rec, section, centre); }
            catch (Exception ex)
            {
                Log.Write("bands: a wrapped band was not laid out: " + ex);
                lay.Refusal = "The wrapped band could not be worked out (details in the log).";
            }
            return lay;
        }

        private static void LayIn(Layout lay, Input inp, BandRecord rec, BandGeometry.Art section, BandGeometry.Art centre)
        {
            if (rec?.Wrap == null) { lay.Refusal = "The band does not wrap."; return; }
            var why = rec.Refusal();
            if (why != null) { lay.Refusal = why; return; }
            if (inp == null || inp.EndKey != rec.Wrap.EndKey || inp.Get(inp.EndKey) == null) { lay.Refusal = "The end face page the band is made from was not found."; return; }
            var ring = RingOf(inp, out var missing);
            if (ring == null) { lay.Refusal = "The tablet's face pages were not found round it. Import its faces from the Shape Builder (Import / Update) first."; return; }
            var (before, after) = Distances(rec.Wrap.EndKey, rec.Wrap.Front, rec.Wrap.Back);
            var plan = BandGeometry.Unroll(ring, rec.Wrap.EndKey, before, after, rec.Wrap.All);
            lay.Plan = plan;
            if (plan.Refusal != null) { lay.Refusal = plan.Refusal; return; }

            // every face the band goes on needs its page, and none may be Rock Pitch
            var gone = plan.Parts.Where(p => missing.Contains(p.Key) || inp.Get(p.Key) == null).Select(p => Label(inp, p.Key)).Distinct().ToList();
            if (gone.Count > 0)
            {
                lay.Refusal = "The band goes on to the " + Words(gone) + ", but " + (gone.Count == 1 ? "it has" : "they have") + " no face page. Import "
                    + (gone.Count == 1 ? "that face" : "those faces") + " from the Shape Builder (Import / Update), then build the band again.";
                return;
            }
            var rock = plan.Parts.Where(p => inp.Get(p.Key).Rock).Select(p => Label(inp, p.Key)).Distinct().ToList();
            if (rock.Count > 0)
            {
                lay.Refusal = "The " + Words(rock) + (rock.Count == 1 ? " is" : " are") + " Rock Pitch, so a band cannot be blasted on to "
                    + (rock.Count == 1 ? "it" : "them") + ". Make the ends polished or sawn first in the Shape Builder, then build the band.";
                return;
            }

            // the tops joined round the ring (y from the stone's bottom)
            Func<double, double> topAt = null;
            if (!rec.Straight)
            {
                var tops = new Dictionary<string, ShapesLine>();
                // each face needs a top to follow; the height is then read from its whole outline, right out to the arris
                // (band builder review, 2026-12-14: the trimmed top line left a step at a rounded or serp corner)
                foreach (var p in plan.Parts)
                {
                    var outline = inp.Get(p.Key).Outline;
                    tops[p.Key] = BandGeometry.TopLine(outline) == null ? null : outline;
                }
                topAt = BandGeometry.RingTop(plan, tops);
                if (topAt == null) { lay.Refusal = "A face the band goes on has no top for the band to follow. Use Straight across instead."; return; }
            }
            double h = rec.Height;
            foreach (var p in plan.Parts)
            {
                var face = inp.Get(p.Key);
                var strip = BandGeometry.RingStrip(p, topAt, rec.Offset, rec.Y, h, Past);
                if (strip.Any(q => q.Y < -1e-6)) { lay.Refusal = "The band runs off the bottom of the " + Label(inp, p.Key) + ". Make the offset or the band height smaller."; return; }
                if (rec.Straight && rec.Y + h > face.H + 1e-6) { lay.Refusal = "The band is above the top of the " + Label(inp, p.Key) + ". Make its height from the bottom smaller."; return; }
                lay.Parts.Add(new PartLayout { Part = p, Strip = strip });
            }
            // owner, 2026-12-14 (answer 6, "By length"): the run along the band's middle, round the faces it covers, once
            Func<double, double> middle = topAt == null ? null : (Func<double, double>)(t => topAt(t) - rec.Offset - h / 2);
            lay.Length = BandGeometry.PathLength(middle, plan.Start, plan.End);
            // each face page's own share of it (a copy of only some pieces is priced by these, SbBands)
            foreach (var pl in lay.Parts) pl.Length = BandGeometry.PathLength(middle, Math.Max(pl.Part.T0, plan.Start), Math.Min(pl.Part.T1, plan.End));
            string where = rec.Wrap.All ? "all the way round" : "on " + plan.Parts.Count + " faces";
            if (!rec.Patterned) { lay.Summary = "Plain band, " + where; return; }

            // the pattern: fitted to the whole run (or round the ring) and bent along it
            BandGeometry.Art art = rec.Pattern.Builtin != null ? BandModel.BuiltinArt(rec.Pattern.Builtin, h) : section;
            if (art == null)
            {
                lay.Refusal = rec.Pattern.SectionId == null
                    ? "Design your own section first (Design my own section), or pick a built-in pattern."
                    : "The section's frame is not in the drawing any more. Design the section again.";
                lay.Parts.Clear();
                return;
            }
            if (!(art.W > 0) || !(art.H > 0)) { lay.Refusal = "The section has no size."; lay.Parts.Clear(); return; }
            if (art.Items.Count == 0) { lay.Refusal = "The section is empty. Draw one section inside its frame first."; lay.Parts.Clear(); return; }
            lay.Notes.AddRange(art.Notes);
            // band builder review, 2026-12-14: a section frame not as high as the band is stretched to it, and the window says so
            var frameNote = BandModel.FrameNote(art.H, h);
            if (frameNote != null) lay.Notes.Add(frameNote);
            bool hasCentre = centre != null && centre.W > 0 && centre.H > 0 && centre.Items.Count > 0;
            if (centre != null) lay.Notes.AddRange(centre.Notes);
            var o = new BandGeometry.TileOptions
            {
                Width = art.W,
                Gap = Math.Max(0, rec.Pattern.Gap),
                Whole = rec.Pattern.Fit != "exact",
                Centre = hasCentre ? centre.W : 0,
                Mirror = rec.Pattern.Mirror
            };
            BandGeometry.TilePlan tiles;
            if (plan.Full) tiles = BandGeometry.PlanRing(plan.Perimeter, plan.Anchor, o);
            else
            {
                // band builder review, 2026-12-14: a centre piece or mirror sits on the middle of the end face (the anchor), not on
                // the middle of the whole run, and each side of it is fitted out on its own (the run onto the front and the run
                // onto the back are seldom the same)
                var open = hasCentre || o.Mirror
                    ? BandGeometry.PlanAround(plan.Anchor - plan.Start, plan.End - plan.Anchor, o)
                    : BandGeometry.PlanTiles(plan.End - plan.Start, o);
                tiles = new BandGeometry.TilePlan { Refusal = open.Refusal, Stretch = open.Stretch };
                foreach (var t in open.Tiles) tiles.Tiles.Add(new BandGeometry.Tile { S0 = t.S0 + plan.Start, S1 = t.S1 + plan.Start, Mirrored = t.Mirrored, Clipped = t.Clipped });
                if (open.Centre != null) tiles.Centre = (open.Centre.Value.S0 + plan.Start, open.Centre.Value.S1 + plan.Start);
            }
            lay.Tiles = tiles;
            if (tiles.Refusal != null) { lay.Refusal = tiles.Refusal; lay.Parts.Clear(); return; }
            lay.Summary = tiles.Summary + ", " + where;

            Func<double, double> middleAt = topAt == null ? (Func<double, double>)(t => rec.Y + h / 2) : t => topAt(t) - rec.Offset - h / 2;
            bool affine = topAt == null;
            double step = Math.Max(0.02, Math.Min(0.1, h / 8));
            var centreTile = hasCentre && tiles.Centre != null ? new BandGeometry.Tile { S0 = tiles.Centre.Value.S0, S1 = tiles.Centre.Value.S1 } : (BandGeometry.Tile?)null;
            foreach (var pl in lay.Parts)
            {
                var p = pl.Part;
                var pieces = new Dictionary<string, (BandGeometry.ArtItem First, (double, double)? Clip, List<List<BandGeometry.Sub>> List)>(StringComparer.Ordinal);
                var order = new List<string>();
                void Put(BandGeometry.Art a, BandGeometry.Tile t, double shift)
                {
                    var band = BandGeometry.Upright(middleAt, t.S0, t.S1, h);
                    bool mirror = t.Mirrored;
                    Func<double, double, (double X, double Y)> map = (x, y) =>
                    {
                        var q = band(mirror ? 1 - x / a.W : x / a.W, y / a.H);
                        return (q.X + shift, q.Y);
                    };
                    (double, double)? clip = t.CutLo.HasValue && t.CutHi.HasValue ? (t.CutLo.Value + shift, t.CutHi.Value + shift) : ((double, double)?)null;
                    string clipKey = clip == null ? "" : "|" + Math.Round(clip.Value.Item1, 6) + ":" + Math.Round(clip.Value.Item2, 6);
                    foreach (var item in a.Items)
                    {
                        var key = (item.Style ?? "") + clipKey;
                        if (!pieces.TryGetValue(key, out var run)) { run = (item, clip, new List<List<BandGeometry.Sub>>()); pieces[key] = run; order.Add(key); }
                        var mapped = BandGeometry.Warp(item.Subs, map, step, affine);
                        if (mapped.Count > 0) run.List.Add(mapped);
                    }
                }
                double reach = Math.Max(Past, art.W);
                foreach (var (t, shift) in On(plan, p, tiles.Tiles, reach)) Put(art, t, shift);
                if (centreTile != null)
                    foreach (var (t, shift) in On(plan, p, new[] { centreTile.Value }, Math.Max(Past, centre.W))) Put(centre, t, shift);
                foreach (var key in order)
                {
                    var (first, clip, list) = pieces[key];
                    var style = new BandModel.StyleRun { Style = first.Style ?? "", Filled = first.Filled, Outline = first.Outline, Pieces = list.Count };
                    style.Layers.AddRange(BandModel.Layers(list, Math.Max(1e-3, first.Outline)));
                    pl.Runs.Add(new Run { Style = style, Clip = clip });
                }
            }
        }

        /// <summary>The sections that reach onto a face page, each with the shift from ring t to the page's x: round a full
        /// ring a whole turn either way too (RingPlan.TilesOn), else as they are.</summary>
        internal static List<(BandGeometry.Tile Tile, double Shift)> On(BandGeometry.RingPlan plan, BandGeometry.RingPart part, IEnumerable<BandGeometry.Tile> tiles, double reach)
        {
            if (plan.Full) return plan.TilesOn(part, tiles, reach);
            return tiles.Where(t => t.S1 >= part.T0 - reach && t.S0 <= part.T1 + reach).Select(t => (t, -part.FaceT)).ToList();
        }

        private static string Label(Input inp, string key)
        {
            var f = inp.Get(key);
            if (f != null && !string.IsNullOrWhiteSpace(f.Label)) return f.Label.Trim();
            return FaceName(key);
        }

        /// <summary>A face's name for messages, from its key ("p1.right" -> "Right End"; an edge strip "edge").</summary>
        internal static string FaceName(string key)
        {
            var local = Split(key).Local ?? key ?? "face";
            switch (local)
            {
                case "front": return "Front";
                case "back": return "Back";
                case "right": return "Right End";
                case "left": return "Left End";
                default: return local.StartsWith("e_", StringComparison.Ordinal) ? "edge" : local;
            }
        }

        private static string Words(List<string> l) => l.Count == 1 ? l[0] : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[l.Count - 1];

        /// <summary>A style's pieces moved by (dx, dy): from a face's frame to its page (pure; the layers keep their order).</summary>
        internal static BandModel.StyleRun Moved(BandModel.StyleRun run, double dx, double dy)
        {
            var m = new BandModel.StyleRun { Style = run.Style, Filled = run.Filled, Outline = run.Outline, Pieces = run.Pieces };
            foreach (var layer in run.Layers)
            {
                var moved = new List<BandGeometry.Sub>(layer.Count);
                foreach (var s in layer)
                {
                    var o = new BandGeometry.Sub { Closed = s.Closed };
                    foreach (var g in s.Segs)
                        o.Segs.Add(new BandGeometry.Seg
                        {
                            Curve = g.Curve, X0 = g.X0 + dx, Y0 = g.Y0 + dy, C1X = g.C1X + dx, C1Y = g.C1Y + dy,
                            C2X = g.C2X + dx, C2Y = g.C2Y + dy, X1 = g.X1 + dx, Y1 = g.Y1 + dy
                        });
                    moved.Add(o);
                }
                m.Layers.Add(moved);
            }
            return m;
        }

        // ------------------------------------------------------------------ the record of each piece

        /// <summary>
        /// The record of a wrapped band's piece on one face page (plan B2: "every page's part carries the same id plus its
        /// part"): the band's record, its part ("end", "front", "back", "far end" or "edge"), the face page it is on and the
        /// page borders it carries on across. The end page's piece is the master copy.
        /// </summary>
        internal static BandRecord RecordFor(BandRecord master, BandGeometry.RingPart part)
        {
            var r = master.Clone();
            r.Id = master.Id;
            r.Part = part.Role ?? "end";
            r.Piece = new BandRecord.PieceRef { FaceKey = part.Key };
            var open = new List<string>();
            if (part.OpenLeft) open.Add("left");
            if (part.OpenRight) open.Add("right");
            r.Open = open.Count > 0 ? open : null;
            return r;
        }

        /// <summary>
        /// The page borders the bands of one face carry on across (the 3D proof's carving draws no wall there): every
        /// border any wrapped band's piece on it is open at, from the band records (DeepCarveSunkBand tag texts) given.
        /// </summary>
        internal static List<string> OpenSides(IEnumerable<string> recordTags)
        {
            var set = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var t in recordTags ?? Enumerable.Empty<string>())
            {
                var r = BandRecord.Parse(t);
                if (r?.Open == null) continue;
                foreach (var o in r.Open) set.Add(o);
            }
            return set.ToList();
        }
    }
}
