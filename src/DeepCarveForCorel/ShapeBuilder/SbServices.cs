using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Fills that are DeepCarve services (2026-12-07, round 6, batch s1; owner answer 3). Starburst is a look in the Shape
    /// Builder (no price line there), but on the quote it is a service. Round 8 (2026-12-08, owner answer 6): Starburst is
    /// one flat price per piece, with no measuring. When Request Quote sends the stone, the add-on only looks whether the
    /// Starburst fill shows anywhere on each piece's face pages (<see cref="Find"/>); each piece (quote line) that has any
    /// gets the DeepCarve service named exactly "Starburst" once, at quantity 1, however many Starburst designs it has.
    /// DeepCarve's Starburst service is per piece, one cell at 350, minimum charge 350 (docs\OwnerAnswers-2026-12-07.md,
    /// 2026-12-08). The add-on never works out the price: the row goes at -1 on the price check and DeepCarve's 409 answer
    /// gives its total. A service DeepCarve does not have, or prices any way but per piece, is not sent, and the user is told
    /// in plain words. <see cref="Table"/> is the fill-to-service table: only Starburst for now; another fill becomes a
    /// service by adding a row. The drawing is read only at the user's press (<see cref="Find"/>, UI thread, no undo step);
    /// everything else here is pure (SbServicesSelfTest).
    /// </summary>
    internal static class SbServices
    {
        /// <summary>One fill that is priced as a DeepCarve service: the CorelDRAW granite finish and the service's exact name.</summary>
        internal sealed class FillService
        {
            public GraniteFinish Fill;
            public string Service;
        }

        /// <summary>The fill-to-service table (owner answer 3: only Starburst for now).</summary>
        internal static readonly IReadOnlyList<FillService> Table = new List<FillService>
        {
            new FillService { Fill = GraniteFinish.Starburst, Service = "Starburst" }
        };

        /// <summary>The DeepCarve service a fill is priced as, or null (not a service fill).</summary>
        internal static string ServiceFor(GraniteFinish? fill)
            => fill == null ? null : Table.FirstOrDefault(t => t.Fill == fill.Value)?.Service;

        /// <summary>The quantity of a service fill on a piece's quote line: always 1, one per piece that has it (round 8).</summary>
        internal const double PerPiece = 1;

        /// <summary>The plain words when DeepCarve has no such service.</summary>
        internal static string NoService(string service) => "DeepCarve has no " + service + " service yet";

        // ------------------------------------------------------------------ looking (the drawing, at the press only)

        /// <summary>A service fill seen on one face page: the piece the page belongs to and the service.</summary>
        internal sealed class Spot
        {
            public string Part;
            public string Service;
        }

        /// <summary>What the face pages of a stone show in service fills (presence only, round 8).</summary>
        internal sealed class Found
        {
            public List<Spot> Spots = new List<Spot>();
            /// <summary>A service fill seen only inside a PowerClip on a face page (not counted, said when that piece has no
            /// other: as round 7, the PowerClip's contents are not taken as showing).</summary>
            public List<Spot> Clipped = new List<Spot>();
            public int Pages;
            /// <summary>The parts (as the face page marks name them) with at least one face page read: a part with none was
            /// not looked at, which is not the same as "no Starburst" (round 7 review).</summary>
            public HashSet<string> Parts = new HashSet<string>(StringComparer.Ordinal);
            /// <summary>Round 11: the sandblast designs and etchings marked for the quote on the face pages (SbArt).</summary>
            public List<SbArt.Mark> Art = new List<SbArt.Mark>();
            /// <summary>Round 11: etched portrait panels with no mark (said, not sent).</summary>
            public List<SbArt.Mark> ArtUnmarked = new List<SbArt.Mark>();
            /// <summary>Round 11 review: marks and etched panels inside a PowerClip or hidden (said, not sent).</summary>
            public List<SbArt.Mark> ArtSkipped = new List<SbArt.Mark>();
            /// <summary>Owner, 2026-12-09: the lettering, marked sandblast designs and panels on the face pages, measured for
            /// the square-foot sandblast (SbBlast).</summary>
            public List<SbBlast.Item> Blast = new List<SbBlast.Item>();
            /// <summary>Owner, 2026-12-14 (band builder, answer 6): the sunk bands on the face pages, priced by their running
            /// length (SbBands).</summary>
            public List<SbBands.Piece> Bands = new List<SbBands.Piece>();
        }

        // the shapes a face page shows: top-level shapes of its visible, printable layers (not "Notes", not master, guides or
        // grid), into groups; a PowerClip's contents are listed apart (clipped), never into effect groups (as FillsGranite.Parts)
        private static List<Shape> Shown(Page page, List<Shape> clipped)
        {
            var list = new List<Shape>();
            foreach (Layer l in page.Layers)
            {
                bool ok;
                try { ok = !l.IsSpecialLayer && !l.Master && l.Visible && l.Printable && !string.Equals((l.Name ?? "").Trim(), "Notes", StringComparison.OrdinalIgnoreCase); }
                catch { ok = false; }
                if (!ok) continue;
                foreach (Shape s in l.Shapes) Collect(s, list, clipped, false, 0);
            }
            return list;
        }

        private static void Collect(Shape s, List<Shape> list, List<Shape> clipped, bool inClip, int depth)
        {
            if (depth > 30) return;
            cdrShapeType t;
            try { t = s.Type; } catch { return; }
            switch (t)
            {
                case cdrShapeType.cdrDropShadowGroupShape:
                case cdrShapeType.cdrBevelGroupShape:
                case cdrShapeType.cdrContourGroupShape:
                case cdrShapeType.cdrExtrudeGroupShape:
                case cdrShapeType.cdrBlendGroupShape:
                case cdrShapeType.cdrCustomEffectGroupShape:
                case cdrShapeType.cdrArtisticMediaGroupShape:
                case cdrShapeType.cdrGuidelineShape:
                    return;
                case cdrShapeType.cdrGroupShape:
                    foreach (Shape c in s.Shapes) Collect(c, list, clipped, inClip, depth + 1);
                    return;
            }
            (inClip ? clipped : list).Add(s);
            PowerClip pc = null;
            try { pc = s.PowerClip; } catch { }
            if (pc != null) foreach (Shape c in pc.Shapes) Collect(c, list, clipped, true, depth + 1);
        }

        private static void Add(List<Spot> list, string part, string service)
        {
            if (!list.Any(x => x.Part == part && string.Equals(x.Service, service, StringComparison.OrdinalIgnoreCase)))
                list.Add(new Spot { Part = part, Service = service });
        }

        /// <summary>
        /// The service fills on the stone's face pages (the pages marked as this stone's faces; the newest page when a face
        /// was imported twice; never the stone's own page, whose linked copies would show the same design twice). For each
        /// page: which service fills show on it, nothing more (round 8: no measuring). Every shape on the page's visible,
        /// printable layers counts, the face's own outline too (any shape whose fill reads as the service fill); an open line
        /// shows no fill and does not count; a shape inside a PowerClip is not counted and is said (<see cref="Found.Clipped"/>).
        /// Lettering never counts (owner, 2026-12-09: "there is no such thing as Starburst lettering"): a text, or a shape
        /// tagged with a lettering role, is lettering whatever its fill, and is measured with the sandblast (SbBlast). Read only, on the UI thread, from the user's press (never in a CorelDRAW event);
        /// makes no undo step.
        /// </summary>
        internal static Found Find(string stone)
        {
            var id = (stone ?? "").Trim();
            var result = new Found();
            if (id.Length == 0) return result;
            return ToolKit.Look(d =>
            {
                // the face pages of this stone by face key: the newest page when one face has two pages
                var pages = new Dictionary<string, (Page Page, int Index, JObject Mark)>(StringComparer.Ordinal);
                int count = 0;
                try { count = d.Pages.Count; } catch { }
                for (int i = 1; i <= count; i++)
                {
                    Page p;
                    try { p = d.Pages[i]; } catch { continue; }
                    if (FillsGranite.IsCopyPage(p)) continue;
                    var mark = SbLinks.Mark(p);
                    if (mark == null || ((string)mark["stone"] ?? "").Trim() != id) continue;
                    var key = (string)mark["key"] ?? ("#" + i);
                    if (!pages.TryGetValue(key, out var have) || have.Index < i) pages[key] = (p, i, mark);
                }
                foreach (var entry in pages.Values)
                {
                    result.Pages++;
                    var part = PartOf(entry.Mark);
                    List<Shape> shapes;
                    var clipped = new List<Shape>();
                    try { shapes = Shown(entry.Page, clipped); }
                    catch (Exception ex) { Log.Write("shape builder: a face page was not read for services: " + ex.GetType().Name); continue; }
                    result.Parts.Add(part);
                    // round 11: the sandblast designs and etchings marked for the quote on this page (SbArt), read only
                    int a0 = result.Art.Count, u0 = result.ArtUnmarked.Count, s0 = result.ArtSkipped.Count, b0 = result.Blast.Count;
                    try { SbArt.Collect(entry.Page, part, SbArt.FaceOf(entry.Mark), result.Art, result.ArtUnmarked, result.ArtSkipped, result.Blast); }
                    catch (Exception ex) { Log.Write("shape builder: a face page was not read for sandblast and etching: " + ex.GetType().Name); }
                    // review (owner, 2026-12-09): a family name typed with no role tag is guessed as the letter count guesses it
                    SbBlast.GuessFamily(result.Blast.Skip(b0).ToList());
                    // owner, 2026-12-08: the face Shape Builder imported first is the primary face (the page mark says it)
                    var prim = entry.Mark?["primary"];
                    bool? primary = prim != null && prim.Type == JTokenType.Boolean ? (bool?)(bool)prim : null;
                    for (int k = a0; k < result.Art.Count; k++) result.Art[k].Primary = primary;
                    for (int k = u0; k < result.ArtUnmarked.Count; k++) result.ArtUnmarked[k].Primary = primary;
                    for (int k = s0; k < result.ArtSkipped.Count; k++) result.ArtSkipped[k].Primary = primary;
                    // a shape in a service fill inside a PowerClip: not counted (round 7 rule kept), said when the piece has no other
                    foreach (var s in clipped)
                    {
                        if (Lettering(s)) continue;   // owner, 2026-12-09: there is no Starburst lettering
                        string service;
                        try { service = ServiceFor(FillsGranite.FinishOf(s, FillsGranite.ReadTag(s))); } catch { continue; }
                        if (service != null) Add(result.Clipped, part, service);
                    }
                    // owner, 2026-12-14 (band builder, answer 6): each band's strip carries its record, read for its length
                    var pageKey = (string)entry.Mark?["key"] ?? "";
                    foreach (var s in shapes)
                    {
                        try { SbBands.Read(s, part, pageKey, result.Bands); }
                        catch (Exception ex) { Log.Write("shape builder: a band was not read for the quote: " + ex.GetType().Name); }
                    }
                    foreach (var s in shapes)
                    {
                        if (Lettering(s)) continue;   // owner, 2026-12-09: there is no Starburst lettering
                        string service;
                        try { service = ServiceFor(FillsGranite.FinishOf(s, FillsGranite.ReadTag(s))); } catch { continue; }
                        if (service == null || result.Spots.Any(x => x.Part == part && string.Equals(x.Service, service, StringComparison.OrdinalIgnoreCase))) continue;
                        if (!ShowsFill(s)) continue;   // an open line shows no fill
                        Add(result.Spots, part, service);
                    }
                }
                return result;
            });
        }

        // owner, 2026-12-09 ("there is no such thing as Starburst lettering"): a text, or a shape tagged with a lettering role
        // (itself or a group it is in), is lettering and never a service fill
        private static bool Lettering(Shape s)
        {
            try { if (s.Type == cdrShapeType.cdrTextShape) return true; } catch { }
            try { return LetteringRoles.TaggedRole(s) != null; } catch { return false; }
        }

        // true unless the shape is an open line (no fill shows); a shape whose outline cannot be read counts, since its fill
        // was read as the service fill
        private static bool ShowsFill(Shape s)
        {
            Curve c = null;
            try { c = s.DisplayCurve; } catch { c = null; }
            if (c == null) return true;
            try { return c.SubPaths.Count > 0 && c.Closed; } catch { return true; }
        }

        // the piece a face page belongs to: its link's part, else the part named before the face key's dot ("main.front")
        private static string PartOf(JObject mark)
        {
            var part = ((string)mark?["link"]?["part"] ?? "").Trim();
            if (part.Length > 0) return part;
            var key = (string)mark?["key"] ?? "";
            int dot = key.IndexOf('.');
            return dot > 0 ? key.Substring(0, dot) : "";
        }

        // ------------------------------------------------------------------ the quote (pure)

        /// <summary>
        /// The service fills each piece has (presence only, round 8): the face pages' spots gathered per piece. A face page of
        /// a piece the stone does not have goes to the stone's only piece when it has one; with several pieces it is not placed
        /// (<paramref name="unplaced"/>, by service). Pure.
        /// </summary>
        internal static Dictionary<string, HashSet<string>> ByPart(IEnumerable<Spot> spots, IList<string> partIds, out HashSet<string> unplaced)
        {
            var have = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            unplaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            foreach (var a in spots ?? Enumerable.Empty<Spot>())
            {
                if (a == null || string.IsNullOrWhiteSpace(a.Service)) continue;
                var part = a.Part ?? "";
                if (!ids.Contains(part))
                {
                    if (ids.Count == 1) part = ids[0];
                    else { unplaced.Add(a.Service); continue; }
                }
                if (!have.TryGetValue(part, out var set)) have[part] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                set.Add(a.Service);
            }
            return have;
        }

        /// <summary>True when <paramref name="have"/> (ByPart) gives piece <paramref name="part"/> the service <paramref name="service"/>.</summary>
        internal static bool Has(Dictionary<string, HashSet<string>> have, string part, string service)
            => have != null && have.TryGetValue(part ?? "", out var set) && set.Contains(service);

        /// <summary>
        /// The part ids (of <paramref name="partIds"/>) with at least one face page read (Found.Parts), mapped as ByPart maps
        /// spots: the part's own id, or the only piece of a one-piece stone. Round 7 review: a piece with no face page read was
        /// not looked at, so it gets no Starburst answer (not "none"). Pure (SbServicesSelfTest).
        /// </summary>
        internal static HashSet<string> PagedParts(IEnumerable<string> seenParts, IList<string> partIds)
        {
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            var paged = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in seenParts ?? Enumerable.Empty<string>())
            {
                var part = p ?? "";
                if (ids.Contains(part)) paged.Add(part);
                else if (ids.Count == 1) paged.Add(ids[0]);
            }
            return paged;
        }

        static JToken Id(string s) => s == null ? (JToken)JValue.CreateNull() : long.TryParse(s, out var n) ? (JToken)n : s;

        /// <summary>
        /// The indexes in <paramref name="rows"/> of the add-on's own service rows, their signatures taken off
        /// <paramref name="mine"/>: first every row whose signature (name and quantity) is exactly one the add-on sent, then
        /// TakeOwn for the rest. So a Starburst added by hand in DeepCarve that is read back before the add-on's own row is
        /// still the one asked about (round 7, batch sb review). Pure (SbServicesSelfTest).
        /// </summary>
        internal static HashSet<int> OwnRows(List<string> mine, IList<JObject> rows)
        {
            var own = new HashSet<int>();
            if (mine == null || rows == null) return own;
            for (int k = 0; k < rows.Count; k++)
            {
                var r = rows[k];
                if (r == null || SbSiteBook.Bool(r["is_price_adjustment"])) continue;
                if (mine.Remove(Sig(r))) own.Add(k);
            }
            for (int k = 0; k < rows.Count; k++)
                if (!own.Contains(k) && TakeOwn(mine, rows[k])) own.Add(k);
            return own;
        }

        /// <summary>
        /// True, and that signature taken off <paramref name="mine"/>, when a service row read back from the quote is one the
        /// add-on sent: a signature of the same service name on that line (each of the row's three name fields is tried, since
        /// which one DeepCarve fills is not yet seen on a real quote) and, round 8, the same quantity when the add-on sent
        /// quantity 1 (Starburst per piece): a Starburst whose quantity is not 1 was changed or added by hand on the site and
        /// is asked about (Keep / Replace). A link saved before round 8 holds a square-feet quantity (e.g. "svc|starburst|3.47"):
        /// that row is still the add-on's own whatever quantity DeepCarve stored, so the next Request Quote replaces it with
        /// quantity 1 without asking. A price adjustment is never the add-on's. Use OwnRows for a whole line, so exact
        /// signatures are matched first. Pure.
        /// </summary>
        internal static bool TakeOwn(List<string> mine, JObject row)
        {
            if (mine == null || mine.Count == 0 || row == null || SbSiteBook.Bool(row["is_price_adjustment"])) return false;
            var names = new[] { "service_type_name", "group_name", "service_group_name" }.Select(k => SbSiteBook.Str(row, k)).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            var qty = Qty(SbSiteBook.Num(row["quantity"]) ?? 1);
            for (int k = 0; k < mine.Count; k++)
            {
                var p = (mine[k] ?? "").Split('|');
                // "svc-off|..." is a row the user chose to leave off (Keep): never taken for a row now on the line, so a
                // Starburst added by hand after that is asked about (round 7 review)
                if (p.Length < 2 || p[0] != "svc") continue;
                if (!names.Any(n => SbSiteBook.SameName(n, p[1]))) continue;
                // round 8: the add-on's own per-piece row is quantity 1; another quantity is the site's (asked about)
                if (p.Length >= 3 && IsFillService(p[1]) && p[2] == Qty(PerPiece) && qty != p[2]) continue;
                // round 11 review: a sandblast or etching row (a count or square inches) is the add-on's own only at the
                // quantity it sent; a quantity changed on the site is asked about (Keep / Replace), as Starburst at quantity 1.
                // Only a service fill (Starburst) keeps the pre-round-8 rule of name alone (its old square-feet signatures).
                if (p.Length >= 3 && !IsFillService(p[1]) && !SameQty(p[2], qty)) continue;
                mine.RemoveAt(k);
                return true;
            }
            return false;
        }

        static string Qty(double q) => q.ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>True for the name of a service fill's service (<see cref="Table"/>: Starburst), one per piece. Pure.</summary>
        internal static bool IsFillService(string name) => Table.Any(t => SbSiteBook.SameName(t.Service, (name ?? "").Trim()));

        // two signature quantities ("0.##" text) within 0.01 of each other
        static bool SameQty(string a, string b)
        {
            if (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                return Math.Abs(x - y) <= 0.01 + 1e-9;
            return string.Equals(a, b, StringComparison.Ordinal);
        }

        /// <summary>
        /// After DeepCarve's 409 answer filled the totals (SbSiteBook.FillTotals): each "is on the quote" sentence of the plan
        /// becomes "Starburst on Die: $350.00 (DeepCarve's price)." with the total DeepCarve gave that row. The add-on adds
        /// no minimum and works out nothing: it shows DeepCarve's number. A row with no total, or one still at the price
        /// check's -1, keeps its sentence. Pure (SbServicesSelfTest).
        /// </summary>
        internal static void SayPrices(JArray items, Plan plan)
        {
            if (items == null || plan == null) return;
            for (int n = 0; n < plan.Added.Count; n++)
            {
                var a = plan.Added[n];
                if (a.Line < 0 || a.Line >= items.Count || a.Line >= plan.Count.Length) continue;
                var row = RowOf(items, plan, n);
                var total = SbSiteBook.Num(row?["total_price"]);
                if (total == null || total.Value < 0) continue;
                const string tail = " is on the quote.";
                // the line's own sentence, by exact text (round 7 review: two pieces with the same words could swap prices)
                var at = a.Said == null ? -1 : plan.Said.IndexOf(a.Said);
                if (at < 0 || !a.Said.EndsWith(tail, StringComparison.Ordinal)) continue;
                var head = a.Said.Substring(0, a.Said.Length - tail.Length);
                plan.Said[at] = head + ": " + Money(total.Value) + " (DeepCarve's price).";
            }
        }

        internal static string Money(double v) => "$" + v.ToString("#,0.00", CultureInfo.InvariantCulture);

        static string NameOf(JObject r) => SbSiteBook.Str(r, "service_type_name", "group_name", "service_group_name");

        /// <summary>
        /// The service row of plan.Added[<paramref name="index"/>]: rows are put on a line's first Count[line] in the order
        /// they are added, so the n-th Added entry of a service name on a line is the n-th row of that name there (band
        /// review, 2026-12-14: two "Sunk Band" rows on one line, one per band, each keep their own row, not the first's).
        /// Null when there is none. Pure.
        /// </summary>
        internal static JObject RowOf(JArray items, Plan plan, int index)
        {
            if (items == null || plan == null || index < 0 || index >= plan.Added.Count) return null;
            var a = plan.Added[index];
            if (a.Line < 0 || a.Line >= items.Count || a.Line >= plan.Count.Length) return null;
            int nth = 0;
            for (int j = 0; j < index; j++)
                if (plan.Added[j].Line == a.Line && SbSiteBook.SameName(plan.Added[j].Service, a.Service)) nth++;
            var same = ((items[a.Line] as JObject)?["service"] as JArray)?.OfType<JObject>().Take(plan.Count[a.Line])
                       .Where(r => SbSiteBook.SameName(NameOf(r), a.Service)).ToList() ?? new List<JObject>();
            return nth < same.Count ? same[nth] : same.FirstOrDefault();
        }

        /// <summary>The services put on the lines with DeepCarve's total of each (null until the 409 answer gave one), for the page.</summary>
        internal static List<object> Rows(JArray items, Plan plan, bool priced)
        {
            var list = new List<object>();
            if (plan == null) return list;
            for (int n = 0; n < plan.Added.Count; n++)
            {
                var a = plan.Added[n];
                double? total = null;
                double quantity = PerPiece;
                if (items != null && a.Line >= 0 && a.Line < items.Count && a.Line < plan.Count.Length)
                {
                    var row = RowOf(items, plan, n);
                    // round 11: a sandblast or etching row carries a count or square inches, not 1
                    quantity = SbSiteBook.Num(row?["quantity"]) ?? PerPiece;
                    if (priced)
                    {
                        total = SbSiteBook.Num(row?["total_price"]);
                        if (total != null && total.Value < 0) total = null;
                    }
                }
                list.Add(new { line = a.Line + 1, service = a.Service, quantity, total });
            }
            return list;
        }

        /// <summary>
        /// One service row in the shape recorded on the site (QuoteIntegration section 3): the service's entry id and cell id,
        /// its name, the quantity and the total (the price check's -1 until DeepCarve answers). service_group_name is left
        /// empty (its value on a real quote was never read).
        /// </summary>
        internal static JObject Row(SbSiteBook.Cell cell, string name, double quantity, double total)
            => new JObject
            {
                ["fk_service_rate_group_id"] = Id(cell?.GroupId),
                ["fk_service_rate_price_id"] = Id(cell?.CellId),
                ["group_name"] = name,
                ["service_group_name"] = null,
                ["service_type_name"] = name,
                ["quantity"] = quantity,
                ["total_price"] = total,
                ["is_price_adjustment"] = false,
                ["fk_adjustment_type_id"] = null,
                ["price_adjustment_type"] = null,
                ["adjusted_price"] = null
            };

        /// <summary>
        /// The signature of a service row (its name and quantity), to tell the add-on's own service rows from ones added on the
        /// DeepCarve site at the next revision. Pure.
        /// </summary>
        internal static string Sig(JObject s)
        {
            if (s == null) return "";
            var name = SbSiteBook.Str(s, "service_type_name", "group_name", "service_group_name") ?? "";
            var q = SbSiteBook.Num(s["quantity"]) ?? 1;
            return "svc|" + name.Trim().ToLowerInvariant() + "|" + q.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>The service rows put on the lines (how many on each line, first in its list) and the words for the user.</summary>
        internal sealed class Plan
        {
            public int[] Count = new int[0];
            public List<string> Said = new List<string>();
            /// <summary>Each row put on a line, with its own "is on the quote" sentence in Said (found by exact text, round 7 review).</summary>
            public List<(int Line, string Service, string Said)> Added = new List<(int, string, string)>();
            /// <summary>The lines whose DeepCarve services list could not be read, so nothing was put on them (round 7 review).</summary>
            public HashSet<int> NoList = new HashSet<int>();
            /// <summary>Owner, 2026-12-09: the shop's own price lines per line (SbBlast: "Sandblast: 3.47 sq ft x $151 = $523.97
            /// (minimum $280)", "Custom Corner etching: $350"), written under each piece in the quote note.</summary>
            public List<(int Line, string Text)> Shop = new List<(int, string)>();
            /// <summary>The sentences of Said that repeat a Shop line (left out of the note's general words).</summary>
            public HashSet<string> ShopSaid = new HashSet<string>(StringComparer.Ordinal);
            public string Note => Said.Count == 0 ? "" : string.Join(" ", Said) + " ";
        }

        /// <summary>
        /// Puts each piece's service rows on its quote line: <paramref name="have"/> (ByPart) per piece; <paramref name="partIds"/>
        /// and <paramref name="partNames"/> in the order of the lines; <paramref name="servicesOf"/> gives line i's DeepCarve
        /// services list (GET /api/pricing/services/for-line-item for its granite and item type), or null when it could not be
        /// read. The service is found by exact name (case and spaces do not matter) and goes on the line once, at quantity 1
        /// (round 8: one flat price per piece that has it). Not sent, and said plainly: a service DeepCarve does not have
        /// ("DeepCarve has no Starburst service yet"), a list that could not be read, and a service DeepCarve prices any way
        /// but per piece (square or linear foot would price the piece's own size). Pure (SbServicesSelfTest).
        /// </summary>
        internal static Plan Put(JArray items, IList<string> partIds, IList<string> partNames, Dictionary<string, HashSet<string>> have,
                                 Func<int, JToken> servicesOf, Func<int, string> bracketOf, double total, Pricing.PricingMap map = null)
        {
            var plan = new Plan { Count = new int[items?.Count ?? 0] };
            if (items == null || have == null) return plan;
            bool many = items.Count > 1;
            for (int i = 0; i < items.Count; i++)
            {
                var part = partIds != null && i < partIds.Count ? partIds[i] ?? "" : "";
                if (!have.TryGetValue(part, out var set) || set.Count == 0) continue;
                var label = partNames != null && i < partNames.Count && !string.IsNullOrWhiteSpace(partNames[i]) ? partNames[i].Trim() : "Piece " + (i + 1);
                var on = many ? " on " + label : "";
                JToken list = null;
                foreach (var ours in set.Where(x => !string.IsNullOrWhiteSpace(x)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    // the shop's Services row in the Pricing docker (docs\Pricing-Docker-Plan.md E3.1): DeepCarve's service for it, or
                    // Not sent; no row (or no map): the service of the same name, as before
                    var hit = map?.ServiceByBuiltIn(ours, null);
                    if (hit != null && hit.NotSent)
                    {
                        plan.Said.Add("The " + ours + on + " is set to Not sent in the Pricing docker: add it on the quote in DeepCarve.");
                        continue;
                    }
                    var name = hit?.Name ?? ours;
                    if (list == null) { try { list = servicesOf?.Invoke(i); } catch { list = null; } }
                    if (list == null)
                    {
                        plan.NoList.Add(i);
                        plan.Said.Add("DeepCarve's service list could not be read, so the " + name + on + " is not on the quote: add it on the quote in DeepCarve.");
                        continue;
                    }
                    var cell = SbSiteBook.Service(list, name, bracketOf?.Invoke(i));
                    if (cell == null)
                    {
                        plan.Said.Add(NoService(name) + ", so the " + name + on + " is not on the quote: add it on the quote in DeepCarve.");
                        continue;
                    }
                    // only per piece (one flat price per piece, owner answer 6 of 2026-12-08): square or linear foot would price
                    // the piece's own size, and per instance or an unknown type is refused too; the site's own type, letters
                    // only, must be exactly per_piece: "flat" (read as piece by UnitOf) is refused too
                    if (cell.Unit != "piece" || cell.Pricing != "perpiece")
                    {
                        plan.Said.Add("DeepCarve's " + name + " service is not priced per piece, so the " + name + on + " is not on the quote: add it on the quote in DeepCarve.");
                        continue;
                    }
                    if (!(items[i]["service"] is JArray rows)) items[i]["service"] = rows = new JArray();
                    // the add-on's own rows go first on the line (site rows kept by Keep are added after them)
                    rows.Insert(plan.Count[i], Row(cell, SbSiteBook.Str(Arr(list).FirstOrDefault(e => SbSiteBook.SameName(SbSiteBook.Str(e, "name"), name)), "name") ?? name, PerPiece, total));
                    plan.Count[i]++;
                    var said = name + on + " is on the quote.";
                    plan.Added.Add((i, name, said));
                    plan.Said.Add(said);
                }
            }
            return plan;
        }

        // the entries of a services answer, where SbSiteBook.Service looks for them (entries, or data.entries, or a bare list)
        static IEnumerable<JObject> Arr(JToken list)
            => (list as JArray ?? (list as JObject)?["entries"] as JArray ?? ((list as JObject)?["data"] as JObject)?["entries"] as JArray ?? new JArray()).OfType<JObject>();

        /// <summary>
        /// Takes the plan's own service row number <paramref name="row"/> (one of the first Count[line]) off line
        /// <paramref name="line"/>: it was deleted on the DeepCarve site and the user chose Keep (round 6 review). Its
        /// "is on the quote" sentence goes too. Returns the service name. Pure (SbFinishingSelfTest).
        /// </summary>
        internal static string TakeOff(JArray items, Plan plan, int line, int row)
        {
            if (items == null || plan == null || line < 0 || line >= items.Count || line >= plan.Count.Length || row < 0 || row >= plan.Count[line]) return null;
            if (!(items[line]["service"] is JArray rows) || row >= rows.Count) return null;
            var name = SbSiteBook.Str(rows[row] as JObject, "service_type_name", "group_name", "service_group_name");
            // which row of that name it is on the line: the same Added entry (RowOf), not the first of the name (band review,
            // 2026-12-14: two "Sunk Band" rows on one line)
            int nth = 0;
            for (int k = 0; k < row; k++) if (SbSiteBook.SameName(NameOf(rows[k] as JObject), name)) nth++;
            rows.RemoveAt(row);
            plan.Count[line]--;
            int at = -1;
            for (int j = 0, seen = 0; j < plan.Added.Count; j++)
            {
                if (plan.Added[j].Line != line || !SbSiteBook.SameName(plan.Added[j].Service, name)) continue;
                if (at < 0) at = j;   // the first of the name when there are fewer entries than rows
                if (seen++ == nth) { at = j; break; }
            }
            if (at >= 0)
            {
                var a = plan.Added[at];
                plan.Added.RemoveAt(at);
                // this line's own sentence, by exact text (round 7 review: by name alone, the other piece's could go)
                var said = a.Said == null ? -1 : plan.Said.IndexOf(a.Said);
                if (said >= 0) plan.Said.RemoveAt(said);
            }
            return name;
        }

        /// <summary>
        /// The signature kept for a service row the user chose to leave off (Keep): "svc-off|name|quantity" (round 7 review).
        /// SiteRemoved still finds it (it reads the name only), so the next revision asks about it again; OwnRows and TakeOwn
        /// never take it for a row now on the line. Pure.
        /// </summary>
        internal static string OffSig(string sig)
            => sig != null && sig.StartsWith("svc|", StringComparison.Ordinal) ? "svc-off|" + sig.Substring(4) : sig;

        /// <summary>
        /// The first line (0-based) whose DeepCarve services list could not be read while the quote link says the add-on put a
        /// service row on it last time ("svc|..."), or -1. Sending then would take that row off the quote with no question
        /// (round 7 review), so the revision is refused. Pure (SbServicesSelfTest).
        /// </summary>
        internal static int WouldDrop(Plan plan, JArray linkSvc)
        {
            if (plan == null || linkSvc == null) return -1;
            foreach (var i in plan.NoList.OrderBy(x => x))
                if (i >= 0 && i < linkSvc.Count && linkSvc[i] is JArray sigs
                    && sigs.Any(s => s.Type == JTokenType.String && ((string)s).StartsWith("svc|", StringComparison.Ordinal)))
                    return i;
            return -1;
        }

        /// <summary>For each line, the signatures of the service rows this plan put on it (kept with the quote link).</summary>
        internal static JArray Sigs(JArray items, Plan plan)
        {
            var all = new JArray();
            for (int i = 0; i < (items?.Count ?? 0); i++)
            {
                var rows = (items[i]["service"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>();
                int mine = plan != null && i < plan.Count.Length ? plan.Count[i] : 0;
                all.Add(new JArray(rows.Take(mine).Select(r => (JToken)Sig(r))));
            }
            return all;
        }

        /// <summary>
        /// The words for a service fill seen only inside a PowerClip on a piece that has none outside one (<paramref name="clipped"/>,
        /// ByPart of Found.Clipped; not counted, as in round 7), and for a service fill on a face page that belongs to no piece of
        /// the stone (<paramref name="unplaced"/>; inside a PowerClip there: <paramref name="clippedUnplaced"/>, said only when
        /// the same fill outside a PowerClip is not on such a page too). A piece that already has the service gets no PowerClip
        /// words: it is on the quote once anyway. Pure (SbServicesSelfTest).
        /// </summary>
        internal static string Problems(Dictionary<string, HashSet<string>> clipped, Dictionary<string, HashSet<string>> have, ICollection<string> unplaced,
                                        IList<string> partIds = null, IList<string> partNames = null, ICollection<string> clippedUnplaced = null)
        {
            var said = new List<string>();
            var ids = partIds ?? new List<string>();
            foreach (var kv in (clipped ?? new Dictionary<string, HashSet<string>>()).OrderBy(x => ids.IndexOf(x.Key)))
            {
                int i = ids.IndexOf(kv.Key);
                var label = partNames != null && i >= 0 && i < partNames.Count && !string.IsNullOrWhiteSpace(partNames[i]) ? partNames[i].Trim() : i >= 0 ? "Piece " + (i + 1) : "";
                var on = ids.Count > 1 && label.Length > 0 ? " on " + label : "";
                foreach (var name in kv.Value.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    if (!Has(have, kv.Key, name))
                        said.Add("The " + name + on + " is inside a PowerClip, so it is not on the quote: take it out of the PowerClip and press Request Quote again, or add it on the quote in DeepCarve.");
            }
            foreach (var name in (unplaced ?? new List<string>()).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                said.Add("The " + name + " on a face page that belongs to no piece of this stone is not on the quote: add it on the quote in DeepCarve.");
            foreach (var name in (clippedUnplaced ?? new List<string>()).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                if (unplaced == null || !unplaced.Contains(name))
                    said.Add("The " + name + " inside a PowerClip on a face page that belongs to no piece of this stone is not on the quote: take it out of the PowerClip, or add it on the quote in DeepCarve.");
            return said.Count == 0 ? "" : string.Join(" ", said) + " ";
        }

        /// <summary>
        /// The words for a piece whose Shape Builder faces are in a service fill (<paramref name="wants"/>: per line, the services
        /// its faces show, e.g. "Starburst") when none of that fill shows on its face pages (no face pages, or deleted), so the
        /// service is not on the quote. A piece whose fill shows only inside a PowerClip (<paramref name="clipped"/>) is said by
        /// Problems instead. Pure (SbServicesSelfTest).
        /// </summary>
        internal static List<string> Missing(IList<string> partIds, IList<string> partNames, IList<IList<string>> wants, Dictionary<string, HashSet<string>> have,
                                             Dictionary<string, HashSet<string>> clipped = null)
        {
            var said = new List<string>();
            int n = partIds?.Count ?? 0;
            for (int i = 0; i < n && wants != null && i < wants.Count; i++)
            {
                var part = partIds[i] ?? "";
                var label = partNames != null && i < partNames.Count && !string.IsNullOrWhiteSpace(partNames[i]) ? partNames[i].Trim() : "Piece " + (i + 1);
                var on = n > 1 ? " on " + label : "";
                foreach (var name in (wants[i] ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (Has(have, part, name) || Has(clipped, part, name)) continue;
                    said.Add("The " + name + on + " is looked for on the stone's face pages and none was found there, so it is not on the quote: check that face on the Engraving step and press Update, then Request Quote again, or add it on the quote in DeepCarve.");
                }
            }
            return said;
        }
    }
}
