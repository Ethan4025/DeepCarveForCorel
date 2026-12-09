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
    /// Sandblast by the square foot and the Custom Corner etching on the quote (owner, 2026-12-09; docs\Questions-2026-12-08.md,
    /// last section, answers 2 and 3; docs\Night-Queue.md question 3, answered 2026-12-09).
    ///  - Sandblast: "If we only have a family name on a piece it just uses that price, otherwise we will make a sq ft rate
    ///    (minimum of $280 and a rate of $151 a square ft)". At Request Quote each piece's sandblast on its face pages is
    ///    measured (<see cref="Read"/>, inside SbServices.Find): lettering (text, or lettering tagged with a role), designs
    ///    marked "Sandblast design" with Mark for the quote, and frost panels. Each one's area is its bounding box (width x
    ///    height, as SbArt measures marked designs); lettering or a design inside a panel is covered by the panel and not
    ///    counted again; an etching inside a panel is taken out of the panel's area. A piece whose only sandblast is its
    ///    family name (lettering tagged "family" or guessed to be it as the letter count guesses, or a family panel, or a
    ///    panel holding only that) gets no row: the family name's price, as before. Any other piece gets DeepCarve's "Sandblast" service (a
    ///    square-foot service on DeepCarve) at quantity = its square feet, and the quote note says
    ///    "Sandblast: 3.47 sq ft x $151 = $523.97 (minimum $280)".
    ///  - Custom Corner etching: "used if we add an etching into the design, and it will cost $350". A piece with an etching
    ///    in its design (a corner etching, premade scene or custom etching marked for the quote, or an etched portrait panel)
    ///    gets "Custom Corner etching" once, quantity 1, and the note says "Custom Corner etching: $350". Owner, 2026-12-09
    ///    ("Yes, but rename it to Custom Corner etching"): it replaces "Laser Etching - Corner Artwork" for a corner etching
    ///    (SbArt no longer puts corner etchings on Corner Artwork, unless Custom Corner etching is set to Not sent), and the
    ///    name the add-on shows and sends is "Custom Corner etching"; a DeepCarve service still called "Laser Etching - Custom
    ///    Corner" or "Custom Corner" is found too (SbArt.Config.CustomCornerNames).
    /// The add-on never sets a price on the quote: the rows go at the price check's -1 and DeepCarve's 409 answer prices them
    /// (DeepCarve's own price wins; until the owner sets the rates there it may be $0). The shop's $151, $280 and $350 live
    /// in Settings (SbArt.Config, one place) and are only said in the note and shown in the Pricing docker. Everything but
    /// <see cref="Read"/> is pure (SbBlastSelfTest).
    /// </summary>
    internal static class SbBlast
    {
        public const string Family = "family";
        public const string Lettering = "lettering";
        public const string Design = "design";
        public const string Panel = "panel";
        /// <summary>A marked etching or an etched portrait panel: not sandblast; its box is taken out of a panel around it
        /// (review, owner 2026-12-09: an etching inside a frost panel is not billed as sandblast as well).</summary>
        public const string Etch = "etch";

        /// <summary>One sandblasted thing on a face page: the piece, the face, the kind and its bounding box (inches; X, Y
        /// the bottom left corner).</summary>
        internal sealed class Item
        {
            public string Part, Face, Kind;
            public double X, Y, W, H;
            /// <summary>Lettering with no role tag (its role is guessed, <see cref="GuessFamily"/>).</summary>
            public bool Untagged;
            /// <summary>A panel made as a family panel (PanelUnit kind "family"): what it holds is the family name.</summary>
            public bool FamilyPanel;
            /// <summary>The text itself, at the press only (for the guess); null in the self-tests.</summary>
            internal Shape Text;
            public double SqIn => Math.Max(0, W) * Math.Max(0, H);
            internal double CX => X + W / 2;
            internal double CY => Y + H / 2;
            internal bool Holds(Item o) => o.CX >= X - 1e-9 && o.CX <= X + W + 1e-9 && o.CY >= Y - 1e-9 && o.CY <= Y + H + 1e-9;
        }

        // ------------------------------------------------------------------ the drawing (at the press only)

        /// <summary>
        /// Reads one shape for the sandblast area (from SbArt.Walk, only for a visible shape outside a PowerClip): a text, or
        /// a shape or group tagged with a lettering role, is one lettering item (true: its parts are not read again); a frost
        /// panel (Panels: "panel", or a shape marked with a panel kind) is a panel item. A shape kept off the plot page
        /// ("omit": the info bar, labels) or tagged with an etching engraving type is not sandblast. Read only.
        /// </summary>
        internal static bool Read(Shape s, string part, string face, List<Item> blast)
        {
            string own = null;
            try { own = ToolKit.GetTag(s, LetteringRoles.RoleTag); } catch { own = null; }
            bool tagged = !string.IsNullOrWhiteSpace(own);
            bool text = false;
            try { text = s.Type == cdrShapeType.cdrTextShape; } catch { text = false; }
            bool panel = false;
            if (!text && !tagged)
                try { panel = PanelsModel.PieceOf(s) == "panel" || PanelUnit.IsKind(ToolKit.GetTag(s, PanelUnit.KindTag)); } catch { panel = false; }
            if (!text && !tagged && !panel) return false;
            bool lettering = text || tagged;
            if (Skip(s)) return lettering;
            double x = 0, y = 0, w = 0, h = 0;
            try { s.GetBoundingBox(out x, out y, out w, out h); } catch { return lettering; }
            string kind = Panel;
            bool untagged = false, familyPanel = false;
            if (lettering)
            {
                LetterRole? role = tagged ? LetteringRoles.FromTag(own) : null;
                if (role == null) { try { role = LetteringRoles.TaggedRole(s); } catch { role = null; } }
                kind = role == LetterRole.FamilyName ? Family : Lettering;
                untagged = role == null;
            }
            else
            {
                try { familyPanel = ToolKit.GetTag(s, PanelUnit.KindTag) == PanelUnit.Family; } catch { familyPanel = false; }
            }
            blast.Add(new Item { Part = part, Face = face, Kind = kind, X = x, Y = y, W = w, H = h, Untagged = untagged, FamilyPanel = familyPanel, Text = text ? s : null });
            return lettering;
        }

        /// <summary>
        /// Review (owner, 2026-12-09: "If we only have a family name on a piece it just uses that price"): a family name typed
        /// as plain text has no role tag, so its role is guessed the way the letter count guesses it (LetteringRoles.Guess,
        /// as LetteringParts.PartsOf): the texts of each face page together; an untagged text all of whose lines are the
        /// family name becomes the family name. At the press, inside SbServices.Find (read only).
        /// </summary>
        internal static void GuessFamily(IEnumerable<Item> items)
        {
            Relabel(items, group =>
            {
                var texts = group.Where(i => i.Text != null).ToList();
                var family = new HashSet<Item>();
                if (texts.Count == 0) return family;
                List<LetteringRoles.Line> lines;
                try { lines = LetteringRoles.Guess(texts.Select(i => i.Text).Distinct().ToList()); }
                catch (Exception ex) { Log.Write("shape builder: the family name was not guessed for the sandblast: " + ex.GetType().Name); return family; }
                foreach (var i in texts)
                {
                    var own = lines.Where(l => l != null && ReferenceEquals(l.Shape, i.Text) && (l.Words ?? "").Any(char.IsLetterOrDigit)).ToList();
                    if (own.Count > 0 && own.All(l => l.Role == LetterRole.FamilyName)) family.Add(i);
                }
                return family;
            });
            // the texts are not kept past the press
            foreach (var i in items ?? Enumerable.Empty<Item>()) if (i != null) i.Text = null;
        }

        /// <summary>The guess's bookkeeping: the lettering of each piece's face page goes to <paramref name="familyOf"/>
        /// together; an untagged item it names becomes the family name (a tagged one keeps its tag). Pure (SbBlastSelfTest).</summary>
        internal static void Relabel(IEnumerable<Item> items, Func<IList<Item>, ICollection<Item>> familyOf)
        {
            var letters = (items ?? Enumerable.Empty<Item>()).Where(i => i != null && (i.Kind == Lettering || i.Kind == Family)).ToList();
            foreach (var g in letters.GroupBy(i => (i.Part ?? "") + "|" + (i.Face ?? "")))
            {
                if (!g.Any(i => i.Untagged)) continue;
                ICollection<Item> family;
                try { family = familyOf?.Invoke(g.ToList()); } catch { family = null; }
                if (family == null) continue;
                foreach (var i in g) if (i.Untagged && family.Contains(i)) i.Kind = Family;
            }
        }

        // not sandblast: kept off the plot page, or an etching engraving type
        static bool Skip(Shape s)
        {
            try
            {
                if (string.Equals((ToolKit.GetTag(s, PlotDraw.Tag) ?? "").Trim(), "omit", StringComparison.OrdinalIgnoreCase)) return true;
                var engrave = ToolKit.GetTag(s, EngravingTypes.Tag) ?? "";
                return engrave.IndexOf("etch", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ measuring (pure)

        /// <summary>One piece's sandblast: what was counted and its area.</summary>
        internal sealed class Measured
        {
            public int Letters, Designs, Panels;
            public double SqIn, SqFt;
            /// <summary>Square inches of etching inside the counted panels, taken out of their area.</summary>
            public double EtchSqIn;
            /// <summary>True when everything counted is the family name (its lettering, or a panel holding only it).</summary>
            public bool FamilyOnly;
            public bool Any => Letters + Designs + Panels > 0;
        }

        static double R2(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        // the area two boxes share
        static double Overlap(Item a, Item b)
        {
            double w = Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X);
            double h = Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y);
            return w > 0 && h > 0 ? w * h : 0;
        }

        /// <summary>
        /// Measures one piece's items: panels first (a panel inside a larger panel on the same face is covered by it), then
        /// lettering and designs not inside a counted panel; the area is the sum of the counted bounding boxes, in square
        /// inches and square feet (2 decimals). Pure.
        /// </summary>
        internal static Measured Measure(IEnumerable<Item> items)
        {
            var all = (items ?? Enumerable.Empty<Item>()).Where(i => i != null && i.SqIn > 0).ToList();
            var etches = all.Where(i => i.Kind == Etch).ToList();
            var list = all.Where(i => i.Kind != Etch).ToList();
            var m = new Measured();
            var panels = list.Where(i => i.Kind == Panel).ToList();
            var counted = panels.Where(p => !panels.Any(o => o != p && o.Face == p.Face && o.SqIn > p.SqIn + 1e-9 && o.Holds(p))).ToList();
            bool family = true;
            foreach (var p in counted)
            {
                var inside = list.Where(i => i.Kind != Panel && i.Face == p.Face && p.Holds(i)).ToList();
                // review: a family panel holds the family name (its lettering may have no tag); a design in it is more
                bool fam = p.FamilyPanel ? inside.All(i => i.Kind != Design) : inside.Count > 0 && inside.All(i => i.Kind == Family);
                if (!fam) family = false;
                m.Panels++;
                // review: an etching inside the panel is not sandblast (it is priced as an etching)
                var cut = Math.Min(p.SqIn, etches.Where(e => e.Face == p.Face).Sum(e => Overlap(p, e)));
                m.SqIn += p.SqIn - cut;
                m.EtchSqIn += cut;
            }
            foreach (var i in list.Where(i => i.Kind != Panel))
            {
                if (counted.Any(p => p.Face == i.Face && p.Holds(i))) continue;
                if (i.Kind == Design) { m.Designs++; family = false; }
                else { m.Letters++; if (i.Kind != Family) family = false; }
                m.SqIn += i.SqIn;
            }
            m.SqIn = R2(m.SqIn);
            m.EtchSqIn = R2(m.EtchSqIn);
            m.SqFt = R2(m.SqIn / 144);
            m.FamilyOnly = m.Any && family;
            return m;
        }

        static string D(double v) => "$" + v.ToString("#,0.##", CultureInfo.InvariantCulture);

        /// <summary>The shop's sandblast price (said in the note only): square feet x rate, at least the minimum. Pure.</summary>
        internal static double ShopPrice(double sqFt, SbArt.Config c)
        {
            c = c ?? new SbArt.Config();
            return Math.Max(c.SandblastMin, R2(sqFt * c.SandblastRate));
        }

        /// <summary>"Sandblast: 3.47 sq ft x $151 = $523.97 (minimum $280)" (owner, 2026-12-09). Pure.</summary>
        internal static string PriceLine(double sqFt, SbArt.Config c)
        {
            c = c ?? new SbArt.Config();
            return "Sandblast: " + sqFt.ToString("0.00", CultureInfo.InvariantCulture) + " sq ft x " + D(c.SandblastRate) + " = "
                   + SbServices.Money(ShopPrice(sqFt, c)) + " (minimum " + D(c.SandblastMin) + ")";
        }

        /// <summary>The Custom Corner etching's name as the add-on shows it (owner, 2026-12-09: "Custom Corner etching"). Pure.</summary>
        internal static string CornerName(SbArt.Config c)
            => c == null || string.IsNullOrWhiteSpace(c.CustomCorner) ? SbArt.Config.CustomCornerName : c.CustomCorner.Trim();

        /// <summary>"Custom Corner etching: $350" (owner, 2026-12-09). Pure.</summary>
        internal static string CornerLine(SbArt.Config c)
        {
            c = c ?? new SbArt.Config();
            return CornerName(c) + ": " + D(c.CustomCornerPrice);
        }

        static string Plural(int n, string one, string many) => n + " " + (n == 1 ? one : many);

        /// <summary>What was measured, in words: "Sandblast measured: 2 lettering, 1 design, 1 panel; 499.68 sq in (bounding boxes)". Pure.</summary>
        internal static string MeasuredLine(Measured m)
        {
            var what = new List<string>();
            if (m.Letters > 0) what.Add(m.Letters + " lettering");
            if (m.Designs > 0) what.Add(Plural(m.Designs, "design", "designs"));
            if (m.Panels > 0) what.Add(Plural(m.Panels, "panel", "panels"));
            return "Sandblast measured: " + string.Join(", ", what) + "; " + m.SqIn.ToString("0.##", CultureInfo.InvariantCulture) + " sq in (bounding boxes"
                   + (m.EtchSqIn > 0 ? "; " + m.EtchSqIn.ToString("0.##", CultureInfo.InvariantCulture) + " sq in of etching inside panels left out" : "") + ")";
        }

        /// <summary>True when piece <paramref name="part"/> has an etching in its design: a corner etching, premade scene or
        /// custom etching marked for the quote, or an etched portrait panel (marked or not). Pure.</summary>
        internal static bool Etched(IEnumerable<SbArt.Mark> art, IEnumerable<SbArt.Mark> unmarked, string part, IList<string> partIds)
        {
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            bool Mine(SbArt.Mark m) => m != null && SbArt.PartIn(m.Part, ids) == (part ?? "");
            return (art ?? Enumerable.Empty<SbArt.Mark>()).Any(m => Mine(m) && SbArt.IsEtching(m.Kind))
                || (unmarked ?? Enumerable.Empty<SbArt.Mark>()).Any(Mine);
        }

        /// <summary>
        /// True when piece <paramref name="part"/> gets the Custom Corner etching: an etching in its design, a corner etching
        /// too (owner, 2026-12-09: Custom Corner etching replaces Corner Artwork for a corner etching). Only when Custom Corner
        /// etching is set to Not sent do corner etchings go on Corner Artwork (SbArt.Needs): <paramref name="cornerOnly"/> is
        /// then true for a piece whose only etchings are corner etchings. Pure.
        /// </summary>
        internal static bool GetsCustomCorner(IEnumerable<SbArt.Mark> art, IEnumerable<SbArt.Mark> unmarked, string part, IList<string> partIds, SbArt.Config c, out bool cornerOnly)
        {
            c = c ?? new SbArt.Config();
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            bool Mine(SbArt.Mark m) => m != null && SbArt.PartIn(m.Part, ids) == (part ?? "");
            var mine = (art ?? Enumerable.Empty<SbArt.Mark>()).Where(m => Mine(m) && SbArt.IsEtching(m.Kind)).ToList();
            bool other = mine.Any(m => m.Kind != SbArt.Corner) || (unmarked ?? Enumerable.Empty<SbArt.Mark>()).Any(Mine);
            bool corner = mine.Any(m => m.Kind == SbArt.Corner);
            cornerOnly = corner && !other && string.IsNullOrWhiteSpace(c.CustomCorner) && !string.IsNullOrWhiteSpace(c.Corner);
            return other || (corner && !cornerOnly);
        }

        static List<Item> Of(IEnumerable<Item> blast, string part, IList<string> ids)
            => (blast ?? Enumerable.Empty<Item>()).Where(i => i != null && SbArt.PartIn(i.Part, ids) == (part ?? "")).ToList();

        /// <summary>True when piece <paramref name="part"/> needs DeepCarve's services list for a row from here (its sandblast
        /// is more than the family name, or it has an etching). Pure.</summary>
        internal static bool WantsList(IEnumerable<Item> blast, IEnumerable<SbArt.Mark> art, IEnumerable<SbArt.Mark> unmarked, string part, IList<string> partIds)
        {
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            var m = Measure(Of(blast, part, ids));
            return (m.Any && !m.FamilyOnly) || Etched(art, unmarked, part, ids);
        }

        static IEnumerable<JObject> Entries(JToken list)
            => (list as JArray ?? (list as JObject)?["entries"] as JArray ?? ((list as JObject)?["data"] as JObject)?["entries"] as JArray ?? new JArray()).OfType<JObject>();

        /// <summary>
        /// Puts each piece's Sandblast (square feet) and Custom Corner (1) rows on its quote line after the rows already
        /// there (Starburst, the etchings), adds them to <paramref name="plan"/> (revisions, Keep / Replace and DeepCarve's
        /// prices work as for Starburst) and the shop's price lines to plan.Shop for the quote note. A service DeepCarve does
        /// not have, or prices another way (Sandblast: not by the square foot; Custom Corner: not by count), or set to Not
        /// sent in the Pricing docker, is not sent and the words say so; the note line is kept either way. Pure (SbBlastSelfTest).
        /// </summary>
        internal static void Put(JArray items, IList<string> partIds, IList<string> partNames, IEnumerable<Item> blast, IEnumerable<SbArt.Mark> art,
                                 IEnumerable<SbArt.Mark> unmarked, Func<int, JToken> servicesOf, Func<int, string> bracketOf, double total,
                                 SbServices.Plan plan, SbArt.Config c)
        {
            if (items == null || plan == null) return;
            c = c ?? new SbArt.Config();
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            if (plan.Count.Length < items.Count) { var grown = new int[items.Count]; Array.Copy(plan.Count, grown, plan.Count.Length); plan.Count = grown; }
            bool many = items.Count > 1;
            if ((blast ?? Enumerable.Empty<Item>()).Any(i => i != null && SbArt.PartIn(i.Part, ids) == null))
                plan.Said.Add("Sandblast lettering or panels on a face page that belongs to no piece of this stone are not measured: add them on the quote in DeepCarve.");
            for (int i = 0; i < items.Count && i < ids.Count; i++)
            {
                var label = partNames != null && i < partNames.Count && !string.IsNullOrWhiteSpace(partNames[i]) ? partNames[i].Trim() : "Piece " + (i + 1);
                var on = many ? " on " + label : "";
                JToken list = null;
                bool read = false;
                JToken List()
                {
                    if (!read) { read = true; try { list = servicesOf?.Invoke(i); } catch { list = null; } }
                    return list;
                }
                void Shop(string text, bool said)
                {
                    plan.Shop.Add((i, text));
                    if (!said) return;
                    var words = on.Length == 0 ? text : text.Insert(text.IndexOf(':'), on);
                    plan.Said.Add(words + ".");
                    plan.ShopSaid.Add(words + ".");
                }
                // false only when DeepCarve's list was read and has no such service, or prices it another way
                bool Send(string name, double qty, string what, bool sqft)
                {
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        plan.Said.Add("The " + what + on + " is set to Not sent in the Pricing docker: add it on the quote in DeepCarve.");
                        return true;
                    }
                    var l = List();
                    if (l == null)
                    {
                        plan.NoList.Add(i);
                        plan.Said.Add("DeepCarve's service list could not be read, so the " + what + on + " is not on the quote: add it on the quote in DeepCarve.");
                        return true;
                    }
                    // owner, 2026-12-09: "Custom Corner etching" is also found under the DeepCarve service's old names
                    var tried = sqft ? new[] { name.Trim() } : SbArt.Config.CustomCornerNames(name).ToArray();
                    string found = name.Trim();
                    SbSiteBook.Cell cell = null;
                    foreach (var n in tried) { cell = SbSiteBook.Service(l, n, bracketOf?.Invoke(i)); if (cell != null) { found = n; break; } }
                    if (cell == null)
                    {
                        plan.Said.Add(SbServices.NoService(name) + ", so the " + what + on + " is not on the quote: add it on the quote in DeepCarve, or set the service in Settings.");
                        return false;
                    }
                    // Sandblast only by the square foot (quantity = square feet); Custom Corner only by count (one per piece)
                    if (sqft ? cell.Unit != "sqft" : cell.Pricing != "perpiece" && cell.Pricing != "perinstance")
                    {
                        plan.Said.Add("DeepCarve's " + name + " service is not priced " + (sqft ? "by the square foot" : "by count") + ", so the " + what + on + " is not on the quote: add it on the quote in DeepCarve.");
                        return false;
                    }
                    if (!(items[i]["service"] is JArray rows)) items[i]["service"] = rows = new JArray();
                    var exact = SbSiteBook.Str(Entries(l).FirstOrDefault(e => SbSiteBook.SameName(SbSiteBook.Str(e, "name"), found)), "name") ?? found;
                    rows.Insert(plan.Count[i], SbServices.Row(cell, exact, qty, total));
                    plan.Count[i]++;
                    var said = name.Trim() + " (" + what + ")" + on + " is on the quote.";
                    plan.Added.Add((i, name.Trim(), said));
                    plan.Said.Add(said);
                    return true;
                }

                // sandblast (owner, 2026-12-09)
                var m = Measure(Of(blast, ids[i], ids));
                if (m.Any && m.FamilyOnly)
                    Shop("Sandblast: family name only, priced as the family name (no square-foot row)", true);
                else if (m.Any && m.SqFt > 0)
                {
                    Shop(MeasuredLine(m), false);
                    Shop(PriceLine(m.SqFt, c), true);
                    Send(c.Sandblast, m.SqFt, m.SqFt.ToString("0.00", CultureInfo.InvariantCulture) + " sq ft of sandblast", true);
                }

                // the Custom Corner etching, once per piece with an etching, a corner etching too (owner, 2026-12-09)
                if (GetsCustomCorner(art, unmarked, ids[i], ids, c, out var cornerOnly))
                {
                    Shop(CornerLine(c), true);
                    // review: the number of corner etchings stays in the words, and when DeepCarve has no Custom Corner etching
                    // (or prices it another way) the corner etchings still go on Corner Artwork, as before
                    int corners = (art ?? Enumerable.Empty<SbArt.Mark>()).Count(a => a != null && a.Kind == SbArt.Corner && SbArt.PartIn(a.Part, ids) == ids[i]);
                    var cornerWords = corners + (corners == 1 ? " corner etching" : " corner etchings");
                    if (!Send(c.CustomCorner, SbServices.PerPiece, "etching in the design" + (corners > 0 ? ", " + cornerWords : ""), false)
                        && corners > 0 && !string.IsNullOrWhiteSpace(c.Corner))
                    {
                        plan.Said.Add("So the " + cornerWords + on + " go on " + c.Corner.Trim() + " instead.");
                        Send(c.Corner, corners, cornerWords, false);
                    }
                }
                else if (cornerOnly)
                    plan.Said.Add("Custom Corner etching is set to Not sent in the Pricing docker, so the corner etching" + on + " is on " + c.Corner.Trim() + ".");
            }
        }
    }
}
