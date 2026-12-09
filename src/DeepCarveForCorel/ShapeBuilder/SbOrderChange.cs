using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Request Change (round 7, batch cr; owner answer 5): the Shape Builder's button for a stone in an ORDER's drawing. The
    /// page sends the stone as quote.send does (itemType, granite, parts with sizes, stone); this builds the pieces as the add-on
    /// knows them (DeepCarve item type, L x W x H, granite name, and whether Starburst shows on the face pages at the press,
    /// read only; round 8: no measuring) and hands them to <see cref="OrderChange"/>, which reads the order, lists the changes and sends (or, switched
    /// off, copies) the change request. Called on CorelDRAW's thread from a press only (never from a CorelDRAW event); it
    /// changes nothing in the drawing, so it adds no undo step.
    ///   change.compare { itemType, parts }            -> { differs: true | false | null, words } (no call: the kept order list)
    ///   change.draft   { itemType, granite, parts, stone } or { id, chosen: { part: lineId } } -> the window (OrderChange.DraftAsync)
    ///   change.send    { id, reason, another }         -> OrderChange.SendAsync
    ///   change.cancel  { id }                          -> { ok } (the window was closed: nothing kept)
    ///   change.open    { id, copied }                  -> OrderChange.OpenPage (after the add-on's copy failed; round 9 review)
    /// </summary>
    internal static class SbOrderChange
    {
        internal const string NotOnOrderDrawing = "The drawing in front is not an order's. Request Change is for a stone in an order's drawing.";
        internal const string SignedOutText = OrderChange.SignedOutWords;

        /// <summary>The DeepCarve item type of the builder's item type (only the certain ones), or null.</summary>
        internal static string DcType(JToken itemType)
        {
            if (!(itemType is JObject it)) return null;
            if (it["deepcarve"] is JObject dc && ((bool?)dc["certain"] ?? false) && !string.IsNullOrWhiteSpace((string)dc["name"])) return ((string)dc["name"]).Trim();
            return SbPricing.CertainItemTypes.TryGetValue((string)it["id"] ?? "", out var certain) ? certain : null;
        }

        /// <summary>
        /// The pieces from the page's arguments (as quote.send sends them); <paramref name="starburst"/>: the part ids that show
        /// Starburst on their face pages (null: not looked at). <paramref name="paged"/>: the parts with a face page read
        /// (SbServices.PagedParts); a piece not in it gets no Starburst answer, so no Starburst change is listed for it (round 7
        /// review). Null: every piece counts as looked at. Pure.
        /// </summary>
        internal static List<OrderChange.PieceNow> Pieces(JObject args, string dcType, ICollection<string> starburst, ICollection<string> paged = null,
                                                          ICollection<string> clippedOnly = null)
        {
            var parts = (args?["parts"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            if (parts.Count == 0) parts.Add(new JObject { ["id"] = "main", ["name"] = (string)args?["name"], ["granite"] = args?["granite"], ["size"] = args?["size"] });
            var list = new List<OrderChange.PieceNow>();
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                var id = ((string)p["id"] ?? (parts.Count == 1 ? "main" : "#" + i)).Trim();
                var sz = p["size"] as JObject;
                bool? sb = null;
                if (starburst != null) sb = starburst.Contains(id) ? true : paged == null || paged.Contains(id) ? false : (bool?)null;
                // round 8 review: Starburst only inside a PowerClip is not "no Starburst" (not looked at, as Request Quote skips it)
                if (sb == false && clippedOnly != null && clippedOnly.Contains(id)) sb = null;
                // round 14 (assemblies, owner 2026-12-08): each piece in its own item type (a die's base is a Base), else the stone's
                var type = DcType(p["itemType"]) ?? dcType;
                list.Add(new OrderChange.PieceNow
                {
                    Part = id,
                    Name = (string)p["name"] ?? type,
                    ItemType = type,
                    L = SbSiteBook.Num(sz?["length"]) ?? 0,
                    W = SbSiteBook.Num(sz?["width"]) ?? 0,
                    H = SbSiteBook.Num(sz?["height"]) ?? 0,
                    Granite = (string)p["granite"]?["name"] ?? (string)args?["granite"]?["name"],
                    Starburst = sb
                });
            }
            return list;
        }

        /// <summary>
        /// change.compare: whether the stone differs from its order items in the order list the add-on last read (sizes and
        /// granite only; no call, no Starburst). null when it cannot tell (signed out, the order not in the kept list, a piece's
        /// order item not known yet): the button stays navy and the window tells.
        /// </summary>
        public static object Compare(JObject args)
        {
            var order = SbHost.OrderNow();
            if (order == null || !SbPricing.SignedIn) return new { differs = (bool?)null, words = (string)null };
            var dcType = DcType(args?["itemType"]);
            var kept = (AddonRuntime.Client as SessionBridgeClient)?.KeptOrder(order.number);
            // round 9: an order that left production takes no change request (the press is refused with the same words)
            if (kept != null && OrderChange.LeftProduction(kept.DeepCarveStatus)) return new { differs = (bool?)false, words = OrderChange.LeftWords };
            if (dcType == null || kept?.Items == null || kept.Items.Count == 0) return new { differs = (bool?)null, words = (string)null };
            var pieces = Pieces(args, dcType, null);
            var rows = new JArray(kept.Items.Select(it => new JObject
            {
                ["order_line_item_id"] = "n" + it.ItemNumber,
                ["line_item_no"] = it.ItemNumber,
                ["item_type"] = it.PieceType,
                // DeepCarveMapper: granite_length -> WidthInches, granite_width -> ThicknessInches, granite_height -> HeightInches
                ["granite_length"] = it.WidthInches,
                ["granite_width"] = it.ThicknessInches,
                ["granite_height"] = it.HeightInches,
                ["stone_color_name"] = it.Granite
            }));
            var data = new JObject { ["order_number"] = order.number, ["lineItemList"] = rows };
            // the remembered order items are line ids; the kept list has line numbers only: matched by type alone here
            var ids = OrderChange.Match(data, pieces, null, null, out var asks, out var refusal);
            if (refusal != null) return new { differs = (bool?)true, words = refusal };
            if (asks.Count > 0) return new { differs = (bool?)null, words = (string)null };
            var diffs = OrderChange.Diffs(data, pieces, ids);
            return diffs.Count == 0
                ? new { differs = (bool?)false, words = "This stone matches order " + order.number + "." }
                : new { differs = (bool?)true, words = diffs.Count == 1 ? "1 change from order " + order.number + "." : diffs.Count + " changes from order " + order.number + "." };
        }

        /// <summary>change.draft: looks for Starburst on the face pages (read only, now, on CorelDRAW's thread), then reads the order.</summary>
        public static async Task<object> DraftAsync(JObject args)
        {
            var id = (string)args?["id"];
            if (!string.IsNullOrEmpty(id))
            {
                var chosen = (args["chosen"] as JObject)?.Properties().ToDictionary(p => p.Name, p => (string)p.Value, StringComparer.Ordinal)
                             ?? new Dictionary<string, string>();
                return await OrderChange.ChooseAsync(id, chosen, SbPricing.SignedIn);
            }
            var order = SbHost.OrderNow();
            if (order == null) throw new ToolStop(NotOnOrderDrawing);
            if (!SbPricing.SignedIn) throw new ToolStop(SignedOutText);
            var stone = (string)args?["stone"];
            if (string.IsNullOrWhiteSpace(stone)) throw new ToolStop("Put the stone in CorelDRAW first: the change request is made from the stone in the drawing.");
            var dcType = DcType(args?["itemType"]);
            var builderName = (string)args?["itemType"]?["name"] ?? "This piece";
            if (dcType == null) throw new ToolStop(builderName + " is not a DeepCarve item type, so DeepCarve cannot be asked to change it from here. Ask for the change on the DeepCarve site.");

            // whether Starburst shows on the stone's face pages, looked for now (read only); a fault leaves Starburst out of the list
            var notes = new List<string>();
            HashSet<string> starburst = null;
            HashSet<string> paged = null;
            HashSet<string> clippedOnly = null;
            try
            {
                var found = SbServices.Find(stone);
                var parts = Pieces(args, dcType, null).Select(p => p.Part).ToList();
                // only a piece with a face page read is looked at: one with none is not "no Starburst" (round 7 review)
                paged = SbServices.PagedParts(found?.Parts, parts);
                var byPart = SbServices.ByPart(found?.Spots, parts, out var unplaced);
                var clipped = SbServices.ByPart(found?.Clipped, parts, out _);
                starburst = new HashSet<string>(byPart.Where(kv => kv.Value.Contains("Starburst")).Select(kv => kv.Key), StringComparer.Ordinal);
                clippedOnly = new HashSet<string>(clipped.Where(kv => kv.Value.Contains("Starburst") && !starburst.Contains(kv.Key)).Select(kv => kv.Key), StringComparer.Ordinal);
                if (clippedOnly.Count > 0)
                    notes.Add("Some Starburst is inside a PowerClip, so that piece's Starburst is not compared with the order.");
                if (unplaced.Contains("Starburst")) notes.Add("Some Starburst is on a face page that belongs to no piece of this stone and is not counted.");
            }
            catch (ToolStop ex) { notes.Add(ex.Message); starburst = null; }
            catch (Exception ex)
            {
                Log.Write("shape builder: Starburst not read for a change request: " + ex.GetType().Name);
                notes.Add("The face pages could not be read for Starburst, so it is not in the list.");
                starburst = null;
            }
            if (starburst != null && paged != null && paged.Count < Pieces(args, dcType, null).Count)
                notes.Add(paged.Count == 0 ? "The stone has no face pages in CorelDRAW, so its Starburst is not compared with the order."
                                           : "Some pieces have no face pages in CorelDRAW, so their Starburst is not compared with the order.");
            var draft = new OrderChange.Draft { Order = order.number, Stone = stone.Trim(), Pieces = Pieces(args, dcType, starburst, paged, clippedOnly), Notes = notes };
            return await OrderChange.DraftAsync(draft, SbPricing.SignedIn);
        }

        public static Task<object> SendAsync(JObject args)
            => OrderChange.SendAsync((string)args?["id"], (string)args?["reason"], (bool?)args?["another"] ?? false, SbPricing.SignedIn);

        /// <summary>change.open { id, copied }: the order's Change Request page after the add-on's copy failed (round 9 review).</summary>
        public static object OpenPage(JObject args)
            => OrderChange.OpenPage((string)args?["id"], (bool?)args?["copied"] ?? false);

        public static object Cancel(JObject args)
        {
            OrderChange.Forget((string)args?["id"]);
            return new { ok = true };
        }
    }
}
