using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Pricing
{
    /// <summary>
    /// The quote's details note (docs\Pricing-Docker-Plan.md E4; owner, 2026-12-09: "DeepCarve's price is the price", the
    /// note only tells DeepCarve's estimator everything needed to quote the project). Built only from what Request Quote
    /// already has: the quote.send arguments, the lines, what was built, the services plan and the price copy's time. Never
    /// a customer's details. The only prices of ours are the shop's own lines the owner asked for (owner, 2026-12-09:
    /// "Sandblast: 3.47 sq ft x $151 = $523.97 (minimum $280)", "Custom Corner etching: $350"; SbBlast).
    /// Sent once, after DeepCarve saved the quote (2xx) and this PC kept its link, as a note on the quote
    /// (POST /api/quoting/{quoteNo}/notes { text, version }): the only thing besides the quote itself the add-on writes to
    /// DeepCarve. Off with the setting shapebuilder.quote.packageNote = false. A note that fails never fails the quote.
    /// </summary>
    internal static class QuoteNote
    {
        internal const int MaxChars = 16000;
        internal const string Header = "DeepCarve for CorelDRAW: all information needed to quote this project. DeepCarve's price is the price.";
        internal const string PackageLine = "--- package v1 ---";
        internal const string Shortened = "(shortened)";
        internal const string SettingKey = "shapebuilder.quote.packageNote";

        /// <summary>The note's POST. Null: SbQuote.CallAsync. Self-tests always set a fake (never DeepCarve).</summary>
        internal static Func<string, JObject, Task<SbQuote.Answer>> Poster;

        /// <summary>Whether the note is sent (null: the setting shapebuilder.quote.packageNote, default on). Self-tests set it.</summary>
        internal static Func<bool> Enabled;

        /// <summary>Set by the self-tests: SbQuote.CallAsync then refuses a /notes path (and counts it).</summary>
        internal static bool SelfTesting;

        /// <summary>What the note is built from.</summary>
        internal sealed class Inputs
        {
            public JObject Args;
            public JArray Items;
            public List<SbFinishing.Built> Built;
            public SbServices.Plan Svc;
            public DateTime? CopyUtc;
        }

        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        static string Str(JToken t) => t == null || t.Type == JTokenType.Null ? null : (string)t;

        static List<JObject> PartsOf(JObject args)
        {
            var parts = (args?["parts"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            if (parts.Count == 0) parts.Add(args ?? new JObject());
            return parts;
        }

        /// <summary>The granite's area or length as the PDF's formulas measure it (owner, 2026-12-09 D7), in words.</summary>
        internal static string Area(string dcType, double L, double W, double H)
        {
            switch ((dcType ?? "").Trim())
            {
                case "Base": case "Bevel": case "Flush": return N(Math.Round(L * W / 144, 3)) + " sq ft (L x W)";
                case "Slant": return N(Math.Round(L / 12, 3)) + " ft (L)";
                default: return N(Math.Round(L * H / 144, 3)) + " sq ft (L x H)";
            }
        }

        static string Low(string s) => (s ?? "").Trim().ToLowerInvariant();

        /// <summary>
        /// The Price Matrix key of a piece by the formulas PDF (DeepCarve-Calculation-Formulas-2026-02-26.pdf): Base and Flush
        /// by height, Bevel and the upright types (Tablet, Bench Top, Bench Legs, Pedestal) by width, 4/6/8/10/12 in giving
        /// "4inchprice".."12inchprice"; a Slant by its size 10x14, 10x16, 10x18, 12x16, 12x18 giving 4..12. Null when the size is
        /// not one of those (the estimator then picks it). For the note only: the line sent to DeepCarve is not changed. Pure.
        /// </summary>
        internal static string PriceKey(string dcType, double L, double W, double H)
        {
            string Key(double inches)
            {
                var n = Math.Round(inches);
                return Math.Abs(inches - n) < 0.01 && (n == 4 || n == 6 || n == 8 || n == 10 || n == 12) ? n.ToString("0", CultureInfo.InvariantCulture) + "inchprice" : null;
            }
            switch (Low(dcType))
            {
                case "base": case "flush": return Key(H);
                case "bevel": case "tablet": case "bench top": case "bench legs": case "bench leg": case "pedestal": return Key(W);
                case "slant":
                {
                    double a = Math.Round(Math.Min(W, H), 2), b = Math.Round(Math.Max(W, H), 2);
                    var sizes = new[] { (10.0, 14.0, "4"), (10.0, 16.0, "6"), (10.0, 18.0, "8"), (12.0, 16.0, "10"), (12.0, 18.0, "12") };
                    foreach (var (x, y, k) in sizes) if (a == x && b == y) return k + "inchprice";
                    return null;
                }
                default: return null;
            }
        }

        /// <summary>A square-foot finish's quantity: the granite area (E4.1: Base, Bevel, Flush L x W / 144; the others L x H / 144). Pure.</summary>
        internal static double SqFt(string dcType, double L, double W, double H)
        {
            var t = Low(dcType);
            return Math.Round((t == "base" || t == "bevel" || t == "flush" ? L * W : L * H) / 144, 2);
        }

        /// <summary>
        /// A linear-foot finish's length on one side, in feet to 2 decimals (E4.1, from the formulas PDF): Base, Bevel, Flush,
        /// Bench Top: front/back = L, left/right = W; Tablet, Bench Legs, Pedestal, Slant: top/bottom = L, left/right = H. Null
        /// for a side the PDF does not give for that item type (the note then names the side without a length). Pure.
        /// </summary>
        internal static double? SideFeet(string dcType, string side, double L, double W, double H)
        {
            var t = Low(dcType);
            double? inches = null;
            if (t == "base" || t == "bevel" || t == "flush" || t == "bench top")
                inches = side == "front" || side == "back" ? L : side == "left" || side == "right" ? W : (double?)null;
            else if (t == "tablet" || t == "bench legs" || t == "bench leg" || t == "pedestal" || t == "slant")
                inches = side == "top" || side == "bottom" ? L : side == "left" || side == "right" ? H : (double?)null;
            return inches == null ? (double?)null : Math.Round(inches.Value / 12, 2);
        }

        static string F2(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        static string UnitWords(string unit)
            => unit == "sqft" ? "sq ft" : unit == "linft" ? "linear ft" : unit == "each" ? "each" : unit == "piece" ? "per piece" : unit ?? "";

        /// <summary>The note's text: plain lines per piece, then the package as compact JSON; at most 16,000 characters. Pure.</summary>
        internal static string Build(Inputs x)
        {
            var parts = PartsOf(x?.Args);
            var items = x?.Items ?? new JArray();
            var text = new StringBuilder();
            var pieces = new JArray();
            var stoneId = (Str(x?.Args?["stone"]) ?? "").Trim();
            text.AppendLine(Header);
            if (x?.CopyUtc != null) text.AppendLine("DeepCarve names from the price copy of " + x.CopyUtc.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC.");
            for (int i = 0; i < items.Count; i++)
            {
                var line = items[i] as JObject ?? new JObject();
                var part = i < parts.Count ? parts[i] : new JObject();
                var name = Str(part["name"]) ?? "Piece " + (i + 1);
                var ourType = Str(part["itemType"]?["name"]) ?? Str(x?.Args?["itemType"]?["name"]) ?? "";
                var dcType = Str(line["item_type"]) ?? "";
                double L = SbSiteBook.Num(line["granite_length"]) ?? 0, W = SbSiteBook.Num(line["granite_width"]) ?? 0, H = SbSiteBook.Num(line["granite_height"]) ?? 0;
                var ourGranite = Str(part["granite"]?["name"]) ?? Str(x?.Args?["granite"]?["name"]);
                var granite = Str(line["stone_color_name"]);
                var supplier = Str(line["supplier_name"]);
                var area = Area(dcType, L, W, H);
                // the formulas PDF's key (review, 2026-12-09: not the bracket id the line carries for DeepCarve)
                var priceKey = PriceKey(dcType, L, W, H);
                text.AppendLine();
                text.AppendLine("Piece " + (i + 1) + ": " + name);
                text.AppendLine("  Item type: " + (ourType.Length > 0 ? ourType + " (ours), " : "") + dcType + " (DeepCarve)");
                text.AppendLine("  Size: " + N(L) + " x " + N(W) + " x " + N(H) + " in (L x W x H)");
                text.AppendLine("  Granite: " + (granite ?? "?") + (supplier != null ? ", " + supplier : "")
                                + (ourGranite != null && !SbSiteBook.SameName(ourGranite, granite) ? " (ours: " + ourGranite + ")" : "")
                                + "; stone id " + (Str(line["fk_ps_stone_id"]) ?? "?") + ", price key " + (priceKey ?? "none for this size") + ", " + area);
                var piece = new JObject
                {
                    ["name"] = name, ["ourType"] = ourType, ["dcType"] = dcType, ["size"] = new JArray(L, W, H),
                    ["granite"] = granite, ["supplier"] = supplier, ["stoneId"] = line["fk_ps_stone_id"]?.DeepClone(), ["priceKey"] = priceKey, ["area"] = area
                };

                // the finishing put on the line (not the standard faces), with its quantity worked out as E4.1 says, and the factor
                // said for a tapered end on its own side only (owner, 2026-12-09; review: a straight end merged on the same
                // Straight Side entry is never said to be x 1.5). Only the add-on's own entries: rows kept from DeepCarve at a
                // revision come after them (SbQuote.KeepExtras) and are DeepCarve's own.
                var built = x?.Built != null && i < x.Built.Count ? x.Built[i] : null;
                var fins = new JArray();
                var entries = line["finishing"] as JArray ?? new JArray();
                var placed = built?.Placed ?? new List<SbFinishing.Placed>();
                int ours = built == null ? 0 : Math.Min(entries.Count, built.Entries.Count);
                for (int e = 0; e < ours; e++)
                {
                    var entry = entries[e] as JObject;
                    var on = placed.Where(p => p.Entry == e).ToList();
                    if (on.Count == 0 || on.All(p => p.W.Standard)) continue;
                    var group = Str(entry?["group_name"]) ?? on[0].Group ?? "?";
                    var ft = Str(entry?["type_name"]) ?? on[0].FinishType ?? "";
                    var unit = on[0].Unit;
                    var sideList = PricingMapDefaults.SideNames.Where(sd => entry?[sd]?.Type == JTokenType.Boolean && (bool)entry[sd]).ToList();
                    var factorSides = on.Where(p => p.Factor != 1).SelectMany(p => p.W.Sides).Distinct().ToList();
                    var factor = on.Select(p => p.Factor).DefaultIfEmpty(1).Max();
                    string FactorWords() => " x " + N(factor) + " Straight Side (owner rule)";
                    var matched = on.Any(p => p.W.MatchedBy == SbFinishing.ShopTable) ? "shop table" : "built in";
                    var f = new JObject { ["group"] = group, ["finish"] = ft, ["sides"] = string.Join(", ", sideList), ["unit"] = unit, ["matchedBy"] = matched };
                    string words;
                    if (unit == "linft")
                    {
                        var per = new JObject();
                        var runs = new List<string>();
                        double sum = 0; bool all = sideList.Count > 0;
                        foreach (var sd in sideList)
                        {
                            var ftLen = SideFeet(dcType, sd, L, W, H);
                            if (ftLen == null) { all = false; per[sd] = JValue.CreateNull(); runs.Add(sd + " (length not worked out here)"); }
                            else { sum += ftLen.Value; per[sd] = ftLen.Value; runs.Add(sd + " " + F2(ftLen.Value) + " ft"); }
                            if (factorSides.Contains(sd)) runs[runs.Count - 1] += FactorWords();
                        }
                        f["perSide"] = per;
                        if (all) f["qty"] = Math.Round(sum, 2); else f["qty"] = JValue.CreateNull();
                        words = "linear ft: " + (runs.Count > 0 ? string.Join(", ", runs) : "no side") + (all && sideList.Count > 1 ? "; " + F2(sum) + " ft in all" : "");
                    }
                    else if (unit == "sqft")
                    {
                        var sq = SqFt(dcType, L, W, H);
                        f["qty"] = sq;
                        words = (sideList.Count > 0 ? string.Join(", ", sideList) + ", " : "") + F2(sq) + " sq ft (the granite area)";
                    }
                    else if (unit == "each")
                    {
                        var q = SbSiteBook.Num(entry?["quantity"]) ?? 1;
                        f["qty"] = q;
                        words = (sideList.Count > 0 ? string.Join(", ", sideList) + ", " : "") + "qty " + N(q) + " (each)";
                    }
                    else
                    {
                        f["qty"] = 1;
                        words = (sideList.Count > 0 ? string.Join(", ", sideList) + ", " : "") + "qty 1 (" + UnitWords(unit) + ")";
                    }
                    if (factor != 1 && factorSides.Count > 0)
                    {
                        f["factor"] = factor;
                        f["factorSides"] = new JArray(factorSides);
                        if (unit != "linft") words += FactorWords() + " (" + string.Join(", ", factorSides) + ")";
                    }
                    text.AppendLine("  Finish: " + group + ", " + ft + ", " + words);
                    fins.Add(f);
                }
                piece["finishes"] = fins;

                // held back, with their reason (Add in DeepCarve), and any taken off because they were removed in DeepCarve
                var held = new JArray();
                foreach (var p in placed.Where(p => p.Entry < 0 && !p.W.Standard && !p.W.Free))   // owner, 2026-12-09: a no-charge row is not "Not on the quote"
                {
                    var label = p.W.Label ?? p.W.Key ?? "?";
                    var why = p.Why ?? p.W.Why ?? "";
                    text.AppendLine("  Not on the quote: " + label + ": " + why);
                    held.Add(new JObject { ["what"] = label, ["why"] = why });
                }
                piece["held"] = held;

                // services put on the line (DeepCarve prices them)
                var svc = new JArray();
                foreach (var s in (line["service"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                {
                    var sn = Str(s["service_type_name"]) ?? Str(s["name"]) ?? "?";
                    var q = SbSiteBook.Num(s["quantity"]) ?? 1;
                    text.AppendLine("  Service: " + sn + ", qty " + N(q));
                    svc.Add(new JObject { ["service"] = sn, ["qty"] = q });
                }
                piece["services"] = svc;

                // the shop's own price lines (owner, 2026-12-09: sandblast by the square foot, the Custom Corner etching); DeepCarve's
                // price of the rows above is the price
                var shop = new JArray();
                foreach (var t in (x?.Svc?.Shop ?? new List<(int Line, string Text)>()).Where(t => t.Line == i && !string.IsNullOrWhiteSpace(t.Text)))
                {
                    text.AppendLine("  " + t.Text.Trim());
                    shop.Add(t.Text.Trim());
                }
                if (shop.Count > 0) piece["shop"] = shop;

                // paint (the paint job's contract, PaintCount.Source; left out when it is not there)
                var source = PaintCount.Source;
                if (source != null)
                {
                    IList<PaintUse> uses = null;
                    try { uses = source(PaintCount.Key(stoneId, Str(part["id"]) ?? (parts.Count == 1 ? "main" : "#" + i))); }
                    catch (Exception ex) { Log.Write("quote note: paint not read: " + ex.GetType().Name); }
                    var paint = new JArray();
                    foreach (var u in uses ?? new List<PaintUse>())
                    {
                        if (u == null || string.IsNullOrWhiteSpace(u.Paint)) continue;
                        text.AppendLine("  Paint: " + u.Paint.Trim() + ", " + N(Math.Round(u.SquareInches, 2)) + " sq in");
                        paint.Add(new JObject { ["paint"] = u.Paint.Trim(), ["sqIn"] = Math.Round(u.SquareInches, 2) });
                    }
                    piece["paint"] = paint;
                }
                pieces.Add(piece);
            }
            // the services plan's own words that are not about prices (what was not put on, and why)
            var said = (x?.Svc?.Said ?? new List<string>()).Where(s => s != null && !s.Contains("$") && !(x.Svc.ShopSaid?.Contains(s) ?? false)).ToList();
            if (said.Count > 0) { text.AppendLine(); foreach (var s in said) text.AppendLine(s.Trim()); }

            var head = text.ToString().TrimEnd();
            var package = new JObject { ["v"] = 1, ["copyUtc"] = x?.CopyUtc?.ToString("o"), ["pieces"] = pieces };
            var full = head + "\n\n" + PackageLine + "\n" + package.ToString(Formatting.None);
            if (full.Length <= MaxChars) return full;
            // too long: the package goes first, then the words are cut
            if (head.Length <= MaxChars) return head;
            return head.Substring(0, MaxChars - Shortened.Length - 1) + "\n" + Shortened;
        }

        /// <summary>The page note's words when the note could not be added (the quote itself is fine).</summary>
        internal static string Failed(bool made, string status)
            => "The quote was " + (made ? "made" : "changed") + ", but its details note could not be added (" + status + ").";

        /// <summary>
        /// Adds the note to the quote (only from SbQuote.MakeAsync and ChangeAsync, after a 2xx and Keep). Null when it was
        /// added or is off; else the words for the page. Never throws.
        /// </summary>
        internal static async Task<string> SendAsync(string quoteNo, int version, Inputs x, bool made)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(quoteNo) || !(Enabled ?? (() => ToolSettings.Flag(SettingKey, true)))()) return null;
                var text = Build(x);
                var post = Poster ?? ((p, b) => SbQuote.CallAsync(HttpMethod.Post, p, b));
                var a = await post(SbQuote.QuotingPath + "/" + Uri.EscapeDataString(quoteNo) + "/notes", new JObject { ["text"] = text, ["version"] = version });
                if (a != null && a.Status >= 200 && a.Status < 300)
                {
                    Log.Write("quote note: added to quote " + quoteNo + " (" + text.Length + " characters)");
                    return null;
                }
                Log.Write("quote note: not added to quote " + quoteNo + " (" + (a?.Status.ToString(CultureInfo.InvariantCulture) ?? "no answer") + ")");
                return Failed(made, a == null ? "no answer" : a.Status.ToString(CultureInfo.InvariantCulture));
            }
            catch (ToolStop) { Log.Write("quote note: not added (no connection or signed out)"); return Failed(made, "no connection"); }
            catch (Exception ex) { Log.Write("quote note: not added: " + ex.GetType().Name); return Failed(made, "a problem on this PC"); }
        }
    }
}
