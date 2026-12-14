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
    /// Sunk bands on the quote (owner, 2026-12-14, docs\BandBuilder-Plan.md owner answer 6: "By length, and a check box if it
    /// is shape carved. (we will add a feature for shape carving later)"). At Request Quote each band made with the Band tool
    /// on the stone's face pages is read from its record (<see cref="Read"/>, inside SbServices.Find; the tag
    /// DeepCarveSunkBand on its strip) and goes on its piece's quote line as one service row: DeepCarve's "Sunk Band" (or
    /// "Sunk Band, Shape Carved" when Shape carved is ticked in the Band window), at its running length in linear feet. The
    /// length is the record's (worked out when the band was drawn: along its middle line; for a band wrapped round the
    /// corners the whole run round every face it covers, the same on each piece), so a wrapped band is counted once, not
    /// once per face page piece (<see cref="Bands"/>). A pasted copy that still shares its band's id is its own band (a copy
    /// of only some pieces of a wrapped band at those pieces' own lengths, not the whole run). Both
    /// services must be priced by the linear foot on DeepCarve; DeepCarve's price is the price, and the shop's rates in
    /// Settings are only said in the quote note. Shape carving itself is not built yet: the check box only picks the price.
    /// Everything but <see cref="Read"/> is pure (SbBandsSelfTest).
    /// </summary>
    internal static class SbBands
    {
        /// <summary>One band piece on a face page: the stone piece (part) and face page it is on, the band's id and which
        /// piece of it this is, its record's running length (inches; 0 when the record has none) and the strip's box width
        /// (inches, for a band drawn before its length was kept).</summary>
        internal sealed class Piece
        {
            public string Part, Face, Id, Role;
            public double Length, BoxWidth;
            public bool ShapeCarved, Wrapped;
            /// <summary>A wrapped band's piece: its own share of the run (inches; 0 when the record has none) and how many
            /// face pages the band was drawn on (0 when the record does not say).</summary>
            public double PieceLength;
            public int Of;
        }

        /// <summary>One band on the quote: its length (inches), whether it is shape carved, how many face pages it is on,
        /// and whether the length was measured from the box (a band drawn before 2026-12-14).</summary>
        internal sealed class Band
        {
            public string Part, Id;
            public double Length;
            public bool ShapeCarved, Estimated;
            public int Pieces;
            /// <summary>Only some pieces of a wrapped band (a copy pasted on its own, or left with the old id when the band
            /// took a new one): priced by those pieces' own lengths, not the whole run. <see cref="Of"/>: how many pieces the
            /// whole band has (0 when not known).</summary>
            public bool Partial;
            public int Of;
            public double Feet => R2(Length / 12);
        }

        static double R2(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        // ------------------------------------------------------------------ the drawing (at the press only)

        /// <summary>
        /// Reads one shape of a face page (SbServices.Find, the shapes the page shows, groups opened): a band's strip (it
        /// carries the band record) is one piece. Hidden shapes are not read. Read only.
        /// </summary>
        internal static void Read(Shape s, string part, string face, List<Piece> bands)
        {
            if (s == null || bands == null) return;
            string tag;
            try { tag = ToolKit.GetTag(s, BandModel.Tag); } catch { return; }
            if (string.IsNullOrWhiteSpace(tag)) return;
            try { if (!s.Visible) return; } catch { }
            var rec = BandRecord.Parse(tag);
            if (rec == null) { Log.Write("shape builder: a band's record was not read for the quote"); return; }
            double x = 0, y = 0, w = 0, h = 0;
            try { s.GetBoundingBox(out x, out y, out w, out h); } catch { w = 0; }
            bands.Add(new Piece { Part = part, Face = face, Id = rec.Id, Role = rec.Part, Length = rec.Length, BoxWidth = Math.Max(0, w), ShapeCarved = rec.ShapeCarved, Wrapped = rec.Wrap != null,
                                   PieceLength = rec.PieceLength, Of = rec.Pieces });
        }

        // ------------------------------------------------------------------ the bands (pure)

        /// <summary>
        /// The bands of the pieces read, in the order read: the pieces of one band (same stone piece, same id) on different
        /// face pages are one band, its length the record's (the whole run, counted once). A pasted copy that still shares
        /// the id (a second piece on the same face page in the same role) is a band of its own; a copy holding only some pieces
        /// of a wrapped band (Partial) is priced by those pieces' own lengths, not the whole run. A band whose record has no
        /// length (drawn before 2026-12-14) is measured from its strips' box widths, added up, and is Estimated. Pure.
        /// </summary>
        internal static List<Band> Bands(IEnumerable<Piece> pieces)
        {
            var result = new List<Band>();
            var list = (pieces ?? Enumerable.Empty<Piece>()).Where(p => p != null).ToList();
            foreach (var g in list.GroupBy(p => (p.Part ?? "") + "|" + (p.Id ?? "")))
            {
                // each slot (face page and role) holds one piece of each copy of the band
                var slots = g.GroupBy(p => (p.Face ?? "") + "|" + (p.Role ?? "")).Select(s => s.ToList()).ToList();
                int copies = slots.Max(s => s.Count);
                for (int k = 0; k < copies; k++)
                {
                    var mine = slots.Where(s => s.Count > k).Select(s => s[k]).ToList();
                    var first = mine[0];
                    var withLength = mine.FirstOrDefault(p => p.Length > 0);
                    var b = new Band { Part = first.Part, Id = first.Id, Pieces = mine.Count, ShapeCarved = mine.Any(p => p.ShapeCarved) };
                    // a wrapped band's whole run only when every piece of it is here; a copy of only some of its pieces
                    // (pasted on its own, or left with the old id when the band took a new one) is priced by those
                    // pieces' own lengths (their box widths for a record that has none), not the whole run
                    int of = mine.Max(p => p.Of);
                    bool partial = mine.Any(p => p.Wrapped) && (of > 0 ? mine.Count < of : k > 0);
                    if (partial)
                    {
                        b.Partial = true;
                        b.Of = of;
                        b.Length = mine.Sum(p => p.PieceLength > 0 ? p.PieceLength : p.BoxWidth);
                    }
                    else if (withLength != null) b.Length = withLength.Length;
                    else { b.Length = mine.Sum(p => p.BoxWidth); b.Estimated = true; }
                    if (b.Length > 0) result.Add(b);
                }
            }
            return result;
        }

        /// <summary>True when piece <paramref name="part"/> has a band (so its DeepCarve services list is read). Pure.</summary>
        internal static bool Any(IEnumerable<Piece> pieces, string part, IList<string> partIds)
        {
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            return (pieces ?? Enumerable.Empty<Piece>()).Any(p => p != null && SbArt.PartIn(p.Part, ids) == (part ?? ""));
        }

        static string D(double v) => "$" + v.ToString("#,0.##", CultureInfo.InvariantCulture);
        static string Ft(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>The words of a band: "Sunk band" or "Sunk band, shape carved".</summary>
        internal static string Kind(bool shapeCarved) => shapeCarved ? "Sunk band, shape carved" : "Sunk band";

        /// <summary>
        /// The quote note's line of one band (owner, 2026-12-14): "Sunk band: 6.25 linear ft x $40 = $250.00", or with no
        /// shop rate "Sunk band: 6.25 linear ft (DeepCarve prices it)"; "shape carved" in its name when ticked, and "measured
        /// from its box" for a band drawn before its length was kept. Pure.
        /// </summary>
        internal static string PriceLine(Band b, SbArt.Config c)
        {
            c = c ?? new SbArt.Config();
            double rate = b.ShapeCarved ? c.BandShapeRate : c.BandRate;
            var text = Kind(b.ShapeCarved) + ": " + Ft(b.Feet) + " linear ft";
            text += rate > 0 ? " x " + D(rate) + " = " + SbServices.Money(R2(b.Feet * rate)) : " (DeepCarve prices it)";
            if (b.Partial) text += ", only part of a wrapped band (" + b.Pieces + (b.Of > 0 ? " of its " + b.Of : "") + " face piece" + (b.Pieces == 1 && b.Of <= 0 ? "" : "s") + ")";
            else if (b.Pieces > 1) text += ", round " + b.Pieces + " faces";
            if (b.Estimated) text += ", measured from its box: open the band and build it again for its exact length";
            return text;
        }

        static IEnumerable<JObject> Entries(JToken list)
            => (list as JArray ?? (list as JObject)?["entries"] as JArray ?? ((list as JObject)?["data"] as JObject)?["entries"] as JArray ?? new JArray()).OfType<JObject>();

        /// <summary>
        /// Puts each band on its piece's quote line, after the rows already there: one service row per band, DeepCarve's
        /// sunk band service (or the shape carved one) at quantity = its linear feet, added to <paramref name="plan"/>
        /// (revisions, Keep / Replace and DeepCarve's prices work as for the sandblast) with its line for the quote note in
        /// plan.Shop. A service DeepCarve does not have, or does not price by the linear foot, or set to Not sent in the
        /// Pricing docker, is not sent and the words say so; the note line is kept either way. Pure (SbBandsSelfTest).
        /// </summary>
        internal static void Put(JArray items, IList<string> partIds, IList<string> partNames, IEnumerable<Piece> pieces, Func<int, JToken> servicesOf,
                                 Func<int, string> bracketOf, double total, SbServices.Plan plan, SbArt.Config c)
        {
            if (items == null || plan == null) return;
            c = c ?? new SbArt.Config();
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            if (plan.Count.Length < items.Count) { var grown = new int[items.Count]; Array.Copy(plan.Count, grown, plan.Count.Length); plan.Count = grown; }
            var all = (pieces ?? Enumerable.Empty<Piece>()).Where(p => p != null).ToList();
            if (all.Any(p => SbArt.PartIn(p.Part, ids) == null))
                plan.Said.Add("A band on a face page that belongs to no piece of this stone is not priced: add it on the quote in DeepCarve.");
            bool many = items.Count > 1;
            for (int i = 0; i < items.Count && i < ids.Count; i++)
            {
                var bands = Bands(all.Where(p => SbArt.PartIn(p.Part, ids) == ids[i]));
                if (bands.Count == 0) continue;
                var label = partNames != null && i < partNames.Count && !string.IsNullOrWhiteSpace(partNames[i]) ? partNames[i].Trim() : "Piece " + (i + 1);
                var on = many ? " on " + label : "";
                JToken list = null;
                bool read = false;
                JToken List()
                {
                    if (!read) { read = true; try { list = servicesOf?.Invoke(i); } catch { list = null; } }
                    return list;
                }
                foreach (var b in bands)
                {
                    var text = PriceLine(b, c);
                    plan.Shop.Add((i, text));
                    var what = Ft(b.Feet) + " linear ft of " + Kind(b.ShapeCarved).ToLowerInvariant();
                    var name = b.ShapeCarved ? c.BandShape : c.Band;
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        plan.Said.Add("The " + what + on + " is set to Not sent in the Pricing docker: add it on the quote in DeepCarve.");
                        continue;
                    }
                    var l = List();
                    if (l == null)
                    {
                        plan.NoList.Add(i);
                        plan.Said.Add("DeepCarve's service list could not be read, so the " + what + on + " is not on the quote: add it on the quote in DeepCarve.");
                        continue;
                    }
                    var cell = SbSiteBook.Service(l, name.Trim(), bracketOf?.Invoke(i));
                    if (cell == null)
                    {
                        plan.Said.Add(SbServices.NoService(name.Trim()) + ", so the " + what + on + " is not on the quote: add it on the quote in DeepCarve, or match it in the Pricing docker.");
                        continue;
                    }
                    // a band only by the linear foot (quantity = its running length in feet)
                    if (cell.Unit != "linft")
                    {
                        plan.Said.Add("DeepCarve's " + name.Trim() + " service is not priced by the linear foot, so the " + what + on + " is not on the quote: add it on the quote in DeepCarve.");
                        continue;
                    }
                    if (!(items[i]["service"] is JArray rows)) items[i]["service"] = rows = new JArray();
                    var exact = SbSiteBook.Str(Entries(l).FirstOrDefault(e => SbSiteBook.SameName(SbSiteBook.Str(e, "name"), name.Trim())), "name") ?? name.Trim();
                    rows.Insert(plan.Count[i], SbServices.Row(cell, exact, b.Feet, total));
                    plan.Count[i]++;
                    var said = name.Trim() + " (" + what + ")" + on + " is on the quote.";
                    plan.Added.Add((i, name.Trim(), said));
                    plan.Said.Add(said);
                }
            }
        }
    }
}
