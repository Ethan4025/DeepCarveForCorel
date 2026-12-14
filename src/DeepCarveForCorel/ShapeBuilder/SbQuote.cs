using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Request Quote (formerly Send to Quote): the Shape Builder stone as a quote in DeepCarve's quote module, made or changed only when the user
    /// presses the button (never while typing, never in a CorelDRAW event; it changes nothing in the drawing, so it adds no
    /// undo step). Only what was proven on the site is done (docs\QuoteIntegration-2026-12-07.md section 4):
    ///  - make: POST /api/quoting with a stone total of -1 on every line (CheckTotal; proven on beta 2026-12-07, section 14),
    ///    so DeepCarve answers 409 PRICING_CHANGED with its own price of every line and saves nothing; then the same body
    ///    with DeepCarve's totals saves the quote (201).
    ///  - change: PUT /api/quoting/{quote}/versions/{n} with only { items, total_weight, net_price, list_price } (the body
    ///    proven there; never the whole make body), with the same two steps.
    /// Never called: send (it e-mails the client; the add-on only ever does what the site's "Save quote" does, never "Save
    /// and send"), confirm, decline, delete, new version, refresh.
    /// Request Quote (2026-12-07, round 6; owner answers 4 and 5): the one button at the end of the Shape Builder steps.
    /// A stone in an ORDER's drawing makes no quote (it already belongs to that order). Any other stone gets one quote,
    /// remembered on this PC (shapebuilder.quotes) by the stone's id; pressed again after a change, the same draft is revised
    /// (the proven change call; a true new revision waits for the new-version call to be proven, docs\Later.md). A stone not
    /// yet put in CorelDRAW has no id and is not sent. The answer's own prices are what the page shows on its price lines.
    /// Finishing (round 6, batch q2; docs\FinishingMatch-2026-12-07.md): each piece's billed faces, edges and additions go on
    /// its line as DeepCarve finishing groups, sides and finishes (SbFinishing), every total -1 on the price check; what has
    /// no DeepCarve group, finish or side is not sent and is named back to the page (Add in DeepCarve).
    /// A revision of a quote that has finishing, services or adjustments added on the site asks each time (owner answer 5):
    /// the first answer is { ask } with the rows, and the page calls again with siteExtras "keep" or "replace".
    /// A stone copied on its page (the copy keeps the stone's id) gives the copy its own new id first (owner answer 7, one
    /// undo step), so each stone is its own quote. A NEW quote is for the funeral home or retailer and the contact the user picked
    /// at the press (round 7, batch cp; owner answer 4; SbCustomers, QuoteIntegration section 16): fk_organization_id,
    /// fk_client_org_user_id, client_name and client_email come from the pick. It replaced round 6's "Customer to be chosen".
    /// Nothing is e-mailed by making a quote. A revision never changes the customer. No token, cookie or e-mail is ever logged
    /// or sent to the page.
    /// Service fills (round 6, batch s1; owner answer 3; round 8 owner answer 6): at the press, the add-on looks whether
    /// Starburst shows on each piece's face pages (SbServices.Find, presence only, no measuring), and each piece that has any
    /// gets DeepCarve's "Starburst" service once on its line (quantity 1; total -1 on the price check), in the same make or
    /// revise as the rest of the quote. A service DeepCarve does not have, or does not price per piece, is not sent and the
    /// note says so ("DeepCarve has no Starburst service yet"). After the 409 answer the note gives DeepCarve's own price of
    /// it, e.g. "Starburst on Die: $350.00 (DeepCarve's price)." A stone on an
    /// order makes no quote, so its Starburst never touches a quote (an order change needs DeepCarve's change request, docs\Later.md).
    /// </summary>
    internal static class SbQuote
    {
        private const string QuotesKey = "shapebuilder.quotes";
        internal const string QuotingPath = "/api/quoting";
        private static bool _busy;

        private static string ApiHost => new Uri(DeepCarveSession.ApiBase).GetLeftPart(UriPartial.Authority);

        /// <summary>The words of the plain refusals the page shows.</summary>
        internal const string SignedOutText = "Sign in to DeepCarve first (Settings > DeepCarve account) to request a quote.";
        internal const string NotSentYet = "Other services (lettering, artwork) are not put on the quote from here yet: add them on the quote in DeepCarve.";

        /// <summary>The note after a quote: how many finishing lines went on it and how many were not sent (Add in DeepCarve). Pure.</summary>
        internal static string FinishNote(int sent, int notSent)
        {
            var s = sent == 0 ? "" : sent + (sent == 1 ? " finishing line is" : " finishing lines are") + " on the quote. ";
            var n = notSent == 0 ? "" : notSent + (notSent == 1 ? " finishing line is not on the quote (it says" : " finishing lines are not on the quote (they say") + " Add in DeepCarve): add " + (notSent == 1 ? "it" : "them") + " on the quote in DeepCarve. ";
            return s + n + NotSentYet;
        }
        internal const string NoStoneText = "Put the stone in CorelDRAW first: the quote is kept with that stone.";


        /// <summary>A stone in an order's drawing belongs to that order: no quote (owner answer 4, 2026-12-07).</summary>
        internal static string OnOrderText(string order) => "This stone is on order " + (order ?? "").Trim() + ": press Request Change to ask DeepCarve for a change.";

        /// <summary>
        /// Why Request Quote makes no quote for this stone, or null: signed out, the drawing in front is an order's, or the
        /// stone is not in CorelDRAW yet. Pure (SbQuoteSelfTest); the order is checked before the stone.
        /// </summary>
        internal static string Refusal(bool signedIn, string order, string stone)
        {
            if (!signedIn) return SignedOutText;
            if (!string.IsNullOrWhiteSpace(order)) return OnOrderText(order);
            if (string.IsNullOrWhiteSpace(stone)) return NoStoneText;
            return null;
        }

        /// <summary>
        /// The stone total of the price check: -1, a price no stone can have, so DeepCarve always answers 409 PRICING_CHANGED and
        /// saves nothing (proven on beta 2026-12-07 for Base, Bevel, Tablet and Slant; 1 could match a real $1 line and save).
        /// </summary>
        internal const double CheckTotal = -1;

        // Sent: for each line, the signatures of the finishing entries this PC put on it (SbFinishing.Sig), so the next
        // revision can tell them from rows added on the site (no customer data: group, finish, sides, quantity)
        // Svc: for each line, the signatures of the service rows this PC put on it (the Starburst service, SbServices.Sig)
        // Ids (round 14 review): the part ids of the quote's lines, in their order, when it was made. Line ids are copied by
        // place (SbSiteBook.CopyLineIds), so a revision is refused when the pieces are no longer the same ones in the same
        // order (a piece removed and another added keeps the count but moves the lines). Null for a link made before.
        private sealed class Link { public string QuoteNo; public int Version; public JArray Sent; public JArray Svc; public JArray Ids; }

        // the order and the stone's id only (never a name or sizes, which change)
        private static string KeyOf(string order, string stone) => string.IsNullOrWhiteSpace(stone) ? null : order + "|" + stone.Trim();

        private static Link Find(string key)
        {
            if (key == null) return null;
            try
            {
                var all = ToolSettings.Get<JObject>(QuotesKey);
                if (all?[key] is JObject o && SbSiteBook.Str(o, "quote") is string q) return new Link { QuoteNo = q, Version = (int?)o["version"] ?? 1, Sent = o["sent"] as JArray, Svc = o["svc"] as JArray, Ids = o["ids"] as JArray };
            }
            catch (Exception ex) { Log.Write("shape builder: quote links not read: " + ex.GetType().Name); }
            return null;
        }

        /// <summary>
        /// Remembers (or forgets) a stone's quote on this PC. Links are never dropped for space (a link dropped silently made
        /// Update Quote make a second quote for an old order). False when tools.json could not be saved.
        /// </summary>
        private static bool Keep(string key, Link link)
        {
            try
            {
                var all = ToolSettings.Get<JObject>(QuotesKey) ?? new JObject();
                if (link == null) all.Remove(key);
                else
                {
                    var o = new JObject { ["quote"] = link.QuoteNo, ["version"] = link.Version, ["at"] = DateTime.UtcNow.ToString("o") };
                    if (link.Sent != null) o["sent"] = link.Sent.DeepClone();
                    if (link.Svc != null) o["svc"] = link.Svc.DeepClone();
                    if (link.Ids != null) o["ids"] = link.Ids.DeepClone();
                    all[key] = o;
                }
                ToolSettings.Put(QuotesKey, all);
                if (ToolSettings.LastSaveFailed) { Log.Write("shape builder: quote link not saved (settings file)"); return false; }
                return true;
            }
            catch (Exception ex) { Log.Write("shape builder: quote link not kept: " + ex.GetType().Name); return false; }
        }

        /// <summary>The quote numbers this PC keeps for the order's stones.</summary>
        private static HashSet<string> LinkedQuotes(string order)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                var all = ToolSettings.Get<JObject>(QuotesKey);
                if (all != null)
                    foreach (var p in all.Properties())
                        if (p.Name.StartsWith(order + "|", StringComparison.Ordinal) && p.Value is JObject o && SbSiteBook.Str(o, "quote") is string q) set.Add(q);
            }
            catch (Exception ex) { Log.Write("shape builder: quote links not read: " + ex.GetType().Name); }
            return set;
        }

        /// <summary>The words when a quote was made but this PC could not remember it.</summary>
        internal static string NotRemembered(string quoteNo)
            => "Quote " + quoteNo + " was made, but this PC could not remember it. Change it on the DeepCarve site; pressing Request Quote again would make a second quote.";

        /// <summary>
        /// Why Update Quote must not change the version this PC remembers, or null: the quote head's current_version is
        /// another version (made on the site: a new version, a refresh, a reopened draft), or that version's own status
        /// is not active. Pure (SbQuoteSelfTest). A head without these fields is allowed (as before).
        /// </summary>
        internal static string VersionRefusal(JObject head, string quoteNo, int version)
        {
            if (head == null) return null;
            int? current = null;
            try { current = (int?)head["current_version"]; } catch { current = null; }
            if (current != null && current.Value != version)
                return "Quote " + quoteNo + " has a newer version on the DeepCarve site; change it there. Nothing was changed.";
            if (head["versions"] is JArray versions)
            {
                var mine = versions.OfType<JObject>().FirstOrDefault(v => { try { return (int?)v["ver"] == version; } catch { return false; } });
                var vs = mine == null ? null : SbSiteBook.Str(mine, "status");
                if (vs != null && !string.Equals(vs, "active", StringComparison.OrdinalIgnoreCase))
                    return "Version " + version + " of quote " + quoteNo + " is " + vs.ToLowerInvariant() + " in DeepCarve, so it is not changed from here. Change the quote on the DeepCarve site. Nothing was changed.";
            }
            return null;
        }

        internal const string CopyText = "This stone has a copy on the same page that could not be given its own id, so the quote could change for the wrong one. Delete the copy, or build the second stone as its own stone in the Shape Builder, then try again. Nothing was sent.";

        /// <summary>
        /// Which copy each part of a stone is, on its page (0 = the stone itself, 1, 2 ... = copies): for each page and each
        /// part (part, name and view), the parts from the back of the stacking order to the front (CorelDRAW's ZOrder 1 is the
        /// front; a duplicate or a paste goes in front), so the n-th copy of every part is the same copied stone. Pure
        /// (SbQuoteSelfTest).
        /// </summary>
        internal static int[] CopyNumbers(IList<(int Page, int Z, string Key)> parts)
        {
            var res = new int[parts?.Count ?? 0];
            if (parts == null) return res;
            foreach (var g in Enumerable.Range(0, parts.Count).GroupBy(i => parts[i].Page + "\n" + parts[i].Key))
            {
                int n = 0;
                foreach (var i in g.OrderByDescending(i => parts[i].Z)) res[i] = n++;
            }
            return res;
        }

        /// <summary>
        /// A stone copied on its page keeps the stone's id. Before a quote, each copy gets its own new id (owner answer 7:
        /// each stone is its own quote), as one undo step; the stone itself (the back-most parts) keeps its id. Returns how
        /// many copies got a new id. UI thread, from a button press (never in a CorelDRAW event).
        /// </summary>
        private static int SplitCopies(string stone)
        {
            var id = (stone ?? "").Trim();
            if (id.Length == 0) return 0;
            return ToolKit.Run("Shape Builder: own id for the copied stone", d =>
            {
                var found = new List<(global::Corel.Interop.VGCore.Shape Shape, JObject Tag, int Page, int Z, string Key)>();
                int count = 0;
                try { count = d.Pages.Count; } catch { }
                for (int i = 1; i <= count; i++)
                {
                    global::Corel.Interop.VGCore.Page page;
                    try { page = d.Pages[i]; } catch { continue; }
                    if (SbLinks.Mark(page) != null) continue;
                    List<(global::Corel.Interop.VGCore.Shape Shape, ShapesBuilder.PartTag Tag)> parts;
                    try { parts = ShapesBuilder.Stones(page); } catch { continue; }
                    foreach (var (shape, _) in parts)
                    {
                        try
                        {
                            var text = ToolKit.GetTag(shape, SbDraw.Tag);
                            if (string.IsNullOrEmpty(text)) continue;
                            var tag = JObject.Parse(text);
                            if ((bool?)tag["preview"] == true || ((string)tag["stone"] ?? "").Trim() != id) continue;
                            found.Add((shape, tag, i, shape.ZOrder, ((string)tag["part"] ?? "") + "|" + ((string)tag["name"] ?? "") + "|" + ((string)tag["view"] ?? "")));
                        }
                        catch { }
                    }
                }
                var nums = CopyNumbers(found.Select(f => (f.Page, f.Z, f.Key)).ToList());
                var newIds = new Dictionary<string, string>();
                for (int k = 0; k < found.Count; k++)
                {
                    if (nums[k] == 0) continue;
                    var which = found[k].Page + "|" + nums[k];
                    if (!newIds.TryGetValue(which, out var nid)) newIds[which] = nid = Guid.NewGuid().ToString("N").Substring(0, 12);
                    found[k].Tag["stone"] = nid;
                    ToolKit.SetTag(found[k].Shape, SbDraw.Tag, found[k].Tag.ToString(Formatting.None));
                }
                if (newIds.Count > 0) Log.Write("shape builder: " + newIds.Count + " copied stone(s) given an id of their own before a quote");
                return newIds.Count;
            });
        }

        /// <summary>
        /// How many copies of the stone are on one page: 0 when it is on no page (only stone pages, not face pages, are
        /// given), 1 normally, more when it was copied on a page (Ctrl+D or copy and paste keep the stone's id). A copy on
        /// another page is the same stone (a layout page). Pure (SbQuoteSelfTest).
        /// </summary>
        internal static int CopiesOnAPage(IEnumerable<(int Page, JObject Tag)> parts, string stone)
        {
            var id = (stone ?? "").Trim();
            if (id.Length == 0) return 0;
            var mine = (parts ?? Enumerable.Empty<(int, JObject)>())
                .Where(p => p.Tag != null && (bool?)p.Tag["preview"] != true && ((string)p.Tag["stone"] ?? "").Trim() == id).ToList();
            if (mine.Count == 0) return 0;
            return mine.GroupBy(p => p.Page)
                       .Max(g => g.GroupBy(p => ((string)p.Tag["part"] ?? "") + "|" + ((string)p.Tag["name"] ?? "") + "|" + ((string)p.Tag["view"] ?? "")).Max(k => k.Count()));
        }

        /// <summary>The stone parts on the stone pages (not face pages) of the drawing in front, with their tags. Read only, UI thread.</summary>
        private static List<(int Page, JObject Tag)> PartsInFront()
        {
            return ToolKit.Look(d =>
            {
                var list = new List<(int, JObject)>();
                int count = 0;
                try { count = d.Pages.Count; } catch { }
                for (int i = 1; i <= count; i++)
                {
                    global::Corel.Interop.VGCore.Page page;
                    try { page = d.Pages[i]; } catch { continue; }
                    if (SbLinks.Mark(page) != null) continue;
                    List<(global::Corel.Interop.VGCore.Shape Shape, ShapesBuilder.PartTag Tag)> found;
                    try { found = ShapesBuilder.Stones(page); } catch (Exception ex) { Log.Write("shape builder: a page was not read for the quote: " + ex.GetType().Name); continue; }
                    foreach (var (shape, _) in found)
                    {
                        try
                        {
                            var text = ToolKit.GetTag(shape, SbDraw.Tag);
                            if (!string.IsNullOrEmpty(text)) list.Add((i, JObject.Parse(text)));
                        }
                        catch { }
                    }
                }
                return list;
            });
        }

        /// <summary>
        /// The quote already made for this stone on the site (another PC, or a link this PC lost): the first quote in the
        /// list answer whose reference name is exactly the one Send to Quote gives, and is not archived. Pure (SbQuoteSelfTest).
        /// </summary>
        internal static string SameQuote(JToken list, string referenceName, ICollection<string> linkedHere = null)
        {
            var data = (list as JObject)?["data"] as JArray ?? list as JArray;
            if (data == null || string.IsNullOrWhiteSpace(referenceName)) return null;
            foreach (var q in data.OfType<JObject>())
            {
                var name = SbSiteBook.Str(q, "reference_name");
                var st = SbSiteBook.Str(q, "status");
                if (string.Equals(st, "archived", StringComparison.OrdinalIgnoreCase)) continue;
                // a quote this PC already keeps for another stone of the order (two stones with the same name) is not it
                var no = SbSiteBook.Str(q, "quote_no");
                if (no != null && linkedHere != null && linkedHere.Contains(no)) continue;
                if (name != null && string.Equals(name.Trim(), referenceName.Trim(), StringComparison.Ordinal)) return SbSiteBook.Str(q, "quote_no");
            }
            return null;
        }

        internal static string ReferenceName(string order, string piece)
            => "Order " + order + (string.IsNullOrWhiteSpace(piece) ? "" : ", " + piece.Trim()) + " (Shape Builder)";

        /// <summary>
        /// The reference name of a Request Quote quote (no order): the stone's name and the first 8 characters of its id, so
        /// two stones with the same name are never taken for one another on the site. Pure (SbQuoteSelfTest).
        /// </summary>
        internal static string QuoteReference(string piece, string stone)
        {
            var id = (stone ?? "").Trim();
            if (id.Length > 8) id = id.Substring(0, 8);
            return (string.IsNullOrWhiteSpace(piece) ? "Stone" : piece.Trim()) + " (Shape Builder " + id + ")";
        }

        // the key of a stone with no order (Request Quote); older keys "order|stone" stay as they were
        private static string StoneKey(string stone) => KeyOf("", stone);
        /// <summary>The key this PC keeps a stone's quote (and its customer pick, SbCustomers) under.</summary>
        internal static string StoneKeyOf(string stone) => StoneKey(stone);

        /// <summary>quote.state { stone, name } -> { order, quote, version }: what this PC remembers (no call). With an
        /// order's drawing in front, order is its number and there is no quote (the stone belongs to that order).</summary>
        public static object State(JObject args)
        {
            var order = SbHost.OrderNow();
            if (order != null) return new { order = order.number, quote = (string)null, version = 0 };
            var link = Find(StoneKey((string)args["stone"]));
            return new { order = (string)null, quote = link?.QuoteNo, version = link?.Version ?? 0 };
        }

        // ------------------------------------------------------------------ calls

        internal sealed class Answer { public int Status; public JToken Body; public string Text; }

        /// <summary>How many calls reached a /notes path (SbQuoteSelfTest: 0 in the self-tests).</summary>
        internal static int NotesCalls;

        internal static async Task<Answer> CallAsync(HttpMethod method, string path, JObject body)
        {
            // the quote's details note is the only other thing written to DeepCarve (docs\Pricing-Docker-Plan.md E4): never
            // from a self-test (SbQuoteSelfTest checks NotesCalls stays 0)
            if (path != null && path.IndexOf("/notes", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                NotesCalls++;
                if (Pricing.QuoteNote.SelfTesting) throw new InvalidOperationException("A self-test reached DeepCarve's notes.");
            }
            var session = AddonRuntime.Session;
            if (session == null || !SbPricing.SignedIn) throw new ToolStop(SignedOutText);
            var url = ApiHost + path;
            var json = body == null ? null : body.ToString(Formatting.None);
            try
            {
                var res = await session.SendApiAsync(() =>
                {
                    var req = new HttpRequestMessage(method, url);
                    if (json != null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    return req;
                });
                return new Answer { Status = res.Status, Body = DeepCarveMapper.Parse(res.Body), Text = res.Body };
            }
            catch (NotSignedInException) { throw new ToolStop(SignedOutText); }
            catch (HttpRequestException) { throw new ToolStop("DeepCarve could not be reached. Check the internet connection, then try again. Nothing was changed."); }
            catch (TaskCanceledException) { throw new ToolStop("DeepCarve took too long to answer. Check the quote on the DeepCarve site before you try again."); }
        }

        /// <summary>A refusal from the site in plain words (never the body itself beyond its short message).</summary>
        internal static string SiteError(int status, string body, string what)
        {
            var m = DeepCarveMapper.Message(body);
            // beta 2026-12-07: a 400 says only "Validation Error"; the field is in errors[0].message
            var detail = SbSiteBook.FirstError(DeepCarveMapper.Parse(body));
            if (detail != null) m = m == null ? detail : m.TrimEnd('.') + ": " + detail;
            var said = m == null ? "" : " DeepCarve said: " + m.TrimEnd('.') + ".";
            switch (status)
            {
                case 400: case 422: return "DeepCarve did not take the " + what + "." + said;
                // a second 409: DeepCarve's price changed between the price check and the save
                case 409: return "DeepCarve's prices changed while the " + what + " was being sent. Nothing was saved; press the button again." + said;
                case 403: return "Your DeepCarve account may not make or change quotes. Ask your DeepCarve admin." + said;
                case 404: return "DeepCarve could not find the quote." + said;
                default:
                    return status >= 500 ? "DeepCarve had a problem (" + status + "). Nothing was changed; try again later." + said
                                         : "DeepCarve answered " + status + " to the " + what + "." + said;
            }
        }

        // ------------------------------------------------------------------ quote.send

        /// <summary>
        /// quote.send (Request Quote) { itemType, granite, size, parts: [ { id, name, granite, size } ], stone, name, customer: { org,
        /// contact } } (customer: the ids picked in the page's customer window, needed only when a new quote is made) ->
        /// { quote, version, made, total, status, note, parts: [ { id, total } ] } (parts: DeepCarve's own stone total of
        /// each piece, from the answer, for the price lines). Throws ToolStop with a plain message when signed out, with an
        /// order's drawing in front (OnOrderText), for a piece DeepCarve has no price for, and for every refusal of the site.
        /// </summary>
        public static async Task<object> SendAsync(JObject args)
        {
            var order = SbHost.OrderNow();
            var no = Refusal(SbPricing.SignedIn, order?.number, (string)args["stone"]);
            if (no != null) throw new ToolStop(no);
            if (_busy) throw new ToolStop("The quote is being requested already.");
            // the stone must be in the drawing in front, and only once on its page (a copy keeps the stone's id).
            // Read now, on the UI thread, before the first call.
            List<(int Page, JObject Tag)> inFront;
            try { inFront = PartsInFront(); }
            catch (ToolStop) { throw new ToolStop(NoStoneText); }
            var copies = CopiesOnAPage(inFront, (string)args["stone"]);
            if (copies == 0) throw new ToolStop(NoStoneText);
            int split = 0;
            if (copies > 1)
            {
                // owner answer 7 (2026-12-07): the copy becomes its own stone (a new id), then this stone is quoted
                split = SplitCopies((string)args["stone"]);
                try { inFront = PartsInFront(); } catch (ToolStop) { throw new ToolStop(NoStoneText); }
                if (CopiesOnAPage(inFront, (string)args["stone"]) != 1) throw new ToolStop(CopyText);
            }
            // the service fills (Starburst) on the stone's face pages, looked for now, at the press, on the UI thread (read only)
            SbServices.Found found;
            try { found = SbServices.Find((string)args["stone"]); }
            catch (ToolStop) { throw; }
            catch (Exception ex)
            {
                Log.Write("shape builder: service fills not read: " + ex.GetType().Name);
                throw new ToolStop("The stone's face pages could not be read for Starburst. Nothing was sent.");
            }
            _busy = true;
            try
            {
                var r = await SendCoreAsync(args, found);
                if (split > 0 && r is JObject jo)
                {
                    jo["copied"] = split;
                    jo["note"] = (split == 1 ? "The copy of this stone now has an id of its own, so it gets its own quote. "
                                             : split + " copies of this stone now have ids of their own, so each gets its own quote. ") + (string)jo["note"];
                }
                return r;
            }
            finally { _busy = false; }
        }

        /// <summary>
        /// Each piece's stone total from the lines as sent (DeepCarve's totals after the 409): the page's parts in order,
        /// line i = part i (Items leaves no part out when nothing was refused). Pure (SbQuoteSelfTest).
        /// </summary>
        internal static List<object> PartTotals(JObject args, JArray items)
        {
            var list = new List<object>();
            var parts = (args?["parts"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            for (int i = 0; i < (items?.Count ?? 0); i++)
            {
                var id = i < parts.Count ? (string)parts[i]["id"] : null;
                list.Add(new { id, total = SbSiteBook.Num(items[i]["granite_total_price"]) });
            }
            return list;
        }

        /// <summary>
        /// True only when every line, and every finishing and service on it, carries the price check's impossible total: a
        /// body whose totals could already match DeepCarve's (a $0 line, or totals copied from an earlier answer) would be
        /// SAVED by the first call instead of answered with 409, so it is never sent. A price adjustment kept from the site
        /// keeps its own value (DeepCarve does not price it). Pure (SbQuoteSelfTest).
        /// </summary>
        internal static bool SafeCheckBody(JArray items)
        {
            if (items == null || items.Count == 0) return false;
            foreach (var it in items.OfType<JObject>())
            {
                if (SbSiteBook.Num(it["granite_total_price"]) != CheckTotal) return false;
                foreach (var k in new[] { "finishings", "services", "adjustments" })
                    if (it[k] is JArray other && other.Count > 0) return false;
                if (it["finishing"] != null && !(it["finishing"] is JArray)) return false;
                if (it["service"] != null && !(it["service"] is JArray)) return false;
                foreach (var f in (it["finishing"] as JArray ?? new JArray()))
                    if (!(f is JObject fo) || SbSiteBook.Num(fo["total_price"]) != CheckTotal) return false;
                var svc = (it["service"] as JArray ?? new JArray());
                if (svc.Any(x => !(x is JObject))) return false;
                foreach (var s in SbSiteBook.Priced(svc))
                    if (SbSiteBook.Num(s["total_price"]) != CheckTotal) return false;
            }
            return items.All(x => x is JObject);
        }

        /// <summary>
        /// The finishing on the lines as sent, for the price lines: for each entry, the builder lines it came from and
        /// DeepCarve's total (from the 409 answer). Only the add-on's own entries (the first <c>count</c> of each line). Pure.
        /// </summary>
        internal static List<object> FinishTotals(JArray items, List<SbFinishing.Built> built)
        {
            var list = new List<object>();
            for (int i = 0; i < (items?.Count ?? 0) && i < (built?.Count ?? 0); i++)
            {
                var fin = items[i]["finishing"] as JArray ?? new JArray();
                for (int k = 0; k < built[i].Keys.Count && k < fin.Count; k++)
                    list.Add(new { keys = built[i].Keys[k], total = SbSiteBook.Num(fin[k]["total_price"]), group = SbSiteBook.Str(fin[k], "group_name"), finish = SbSiteBook.Str(fin[k], "type_name") });
            }
            return list;
        }

        /// <summary>
        /// Each part's item type as the page sent it, in the order of the lines (round 14, assemblies: a die, a base and a
        /// sub-base are one stone, each piece its own item type; owner, 2026-12-08): the part's own "itemType", else the
        /// stone's. A part with no "itemType" (every stone before round 14) gives the stone's, so the old single-type result
        /// stays. Pure (SbQuoteSelfTest).
        /// </summary>
        internal static List<JObject> PartItemTypes(JObject args)
        {
            var stone = args?["itemType"] as JObject;
            return PartsOf(args).Select(p => p["itemType"] as JObject ?? stone).ToList();
        }

        /// <summary>The key a part's item type is looked up by once per press: its builder id, else its name. Pure.</summary>
        internal static string TypeKey(JObject itemType) => ((string)itemType?["id"] ?? (string)itemType?["name"] ?? "").Trim();

        /// <summary>
        /// The words when a piece's item type cannot go on a quote. A stone of one piece says what it always said; a piece of
        /// an assembly is named first ("Base: ..."), so the owner knows which one. Pure (SbQuoteSelfTest).
        /// </summary>
        internal static string TypeRefusal(string pieceName, int pieces, string builderName, string dcName, bool notDeepCarve)
        {
            if (string.IsNullOrWhiteSpace(builderName)) builderName = "This piece";
            var text = notDeepCarve
                ? builderName + " is not a DeepCarve item type, so it cannot go on a quote from here."
                : "DeepCarve has no " + dcName + " item type (or its list could not be read). Nothing was sent.";
            var who = (pieceName ?? "").Trim();
            return pieces > 1 && who.Length > 0 ? who + ": " + text : text;
        }

        private static async Task<object> SendCoreAsync(JObject args, SbServices.Found found)
        {
            // each piece's own DeepCarve item type (round 14: one per line, looked up once per item type)
            var parts = PartsOf(args);
            var partTypes = PartItemTypes(args);
            var resolved = new Dictionary<string, (string Id, string Name)?>(StringComparer.Ordinal);
            // a piece is named in a refusal only for an assembly (its parts carry their own item type); a single stone,
            // winged or not, keeps the words it always had
            int named = parts.Any(p => p["itemType"] is JObject) ? parts.Count : 1;
            var lineTypes = new List<SbSiteBook.PartType>();
            for (int i = 0; i < partTypes.Count; i++)
            {
                var itemType = partTypes[i];
                var k = TypeKey(itemType);
                if (!resolved.TryGetValue(k, out var dcType)) resolved[k] = dcType = await SbPricing.DcItemTypeAsync(itemType);
                var pieceName = (string)parts[i]["name"];
                if (dcType == null) throw new ToolStop(TypeRefusal(pieceName, named, (string)itemType?["name"], null, true));
                if (dcType.Value.Id == null) throw new ToolStop(TypeRefusal(pieceName, named, null, dcType.Value.Name, false));
                var axis = (string)itemType?["axis"];
                if (axis != "length" && axis != "width" && axis != "height") axis = SbPricing.ThicknessAxis(itemType);
                lineTypes.Add(new SbSiteBook.PartType { Name = dcType.Value.Name, Id = dcType.Value.Id, Axis = axis });
            }
            if (lineTypes.Count == 0) throw new ToolStop("Nothing was sent: the stone has no pieces.");

            // the price lists read at sign-in (or within the week): never re-read in the middle of a flow (SbPricing.ListsDue);
            // DeepCarve's own 409 answer is the price either way
            var stones = await SbPricing.GetAsync(SbPricing.Paths["stones"], null, false);
            // every color of the Price Matrix (it answers 20 colors a page; beta 2026-12-07), for the preferred supplier
            var matrix = await SbPricing.MatrixAllAsync(false);
            if (stones.Data == null || matrix.Data == null) throw new ToolStop((stones.Problem ?? matrix.Problem ?? "DeepCarve's price lists could not be read.") + " Nothing was sent.");

            // each item type's weight formula (the item type list is already read for its id)
            var types = await SbPricing.GetAsync(SbPricing.Paths["item-types"], null, false);
            if (types.Data != null) foreach (var t in lineTypes) t.Weight = SbSiteBook.WeightFormula(types.Data, t.Name);
            SbSiteBook.PartType TypeOf(int i) => i < lineTypes.Count ? lineTypes[i] : lineTypes[0];

            // one line item per piece of the stone (granite only), each with the price check's impossible total
            var problems = new List<string>();
            var cells = new List<SbSiteBook.StoneCell>();
            // the shop's matches from the Pricing docker (docs\Pricing-Docker-Plan.md E3.1); none: the built-in rules, as before
            var map = Pricing.PricingMap.ForQuote();
            var items = SbSiteBook.Items(args, TypeOf, stones.Data, matrix.Data, CheckTotal, problems, cells, map);
            if (problems.Count > 0) throw new ToolStop("Nothing was sent. " + string.Join("; ", problems) + ".");
            if (items.Count == 0) throw new ToolStop("Nothing was sent: the stone has no pieces.");

            // each piece's billed finishing, by DeepCarve's own finish-rates list for its granite and item type (read once per
            // granite and item type, kept like the other lists); a list that cannot be read sends no finishing for that piece
            // round 11: the sandblast and etching service names and switches from Settings (SbArt), read once for this press
            var artConfig = SbArt.Config.FromSettings();
            if (map != null) artConfig = map.Apply(artConfig);
            var built = await FinishingAsync(args, i => TypeOf(i).Name, i => TypeOf(i).Id, items, cells, found, artConfig, map);

            // the service fills seen on the face pages (Starburst), as DeepCarve services on each piece's line (once, quantity 1);
            // round 11: then the marked sandblast designs and etchings (SbArt: counts and square inches, DeepCarve prices them)
            var svc = await ServicesAsync(args, i => TypeOf(i).Id, items, cells, found, i => TypeOf(i).Name, artConfig, map);

            // the quote's details note (docs\Pricing-Docker-Plan.md E4), sent after the quote is saved and kept
            DateTime? copyUtc = null;
            try { copyUtc = Pricing.PricingCopy.FinishedUtcOf(Pricing.PricingCopy.DefaultRoot); } catch { }   // the manifest only (review, 2026-12-09)
            var noteIn = new Pricing.QuoteNote.Inputs { Args = args, Items = items, Built = built, Svc = svc, CopyUtc = copyUtc };

            var key = StoneKey((string)args["stone"]);
            var link = Find(key);
            if (link != null) return await ChangeAsync(args, key, link, items, built, svc, noteIn);   // a revision never changes the customer
            try { return await MakeAsync(args, key, items, built, svc, noteIn); }
            finally { SbCustomers.Forget(); }   // the names and e-mails read for the window stay in memory no longer than this
        }

        /// <summary>
        /// The service fills of the stone (SbServices): each piece that shows one gets DeepCarve's service of that name on its
        /// line once, at quantity 1, from DeepCarve's services list for the piece's granite and item type (read only for a
        /// piece that has some, kept like the other lists). The plan's note says what went on the quote and what did not.
        /// </summary>
        private static async Task<SbServices.Plan> ServicesAsync(JObject args, Func<int, string> dcIdOf, JArray items, List<SbSiteBook.StoneCell> cells, SbServices.Found found,
                                                                 Func<int, string> dcNameOf = null, SbArt.Config artConfig = null, Pricing.PricingMap map = null)
        {
            var parts = PartsOf(args);
            var ids = parts.Select((p, i) => ((string)p["id"] ?? (parts.Count == 1 ? "main" : "#" + i)).Trim()).ToList();
            var names = parts.Select(p => (string)p["name"]).ToList();
            var have = SbServices.ByPart(found?.Spots, ids, out var unplaced);
            var clipped = SbServices.ByPart(found?.Clipped, ids, out var clippedLost);
            var lists = new Dictionary<int, JToken>();
            for (int i = 0; i < items.Count && i < ids.Count; i++)
            {
                // owner, 2026-12-09: also a piece whose sandblast is more than its family name, or that has an etching (SbBlast)
                if ((!have.TryGetValue(ids[i], out var bySvc) || bySvc.Count == 0) && !SbArt.Any(found?.Art, ids[i], ids)
                    && !SbBlast.WantsList(found?.Blast, found?.Art, found?.ArtUnmarked, ids[i], ids)
                    && !SbBands.Any(found?.Bands, ids[i], ids)) continue;
                var cell = i < cells.Count ? cells[i] : null;
                var got = cell?.StoneId == null ? null : await SbPricing.GetAsync(SbPricing.Paths["services"], SbPricing.LineQuery(cell.StoneId, dcIdOf?.Invoke(i)), false);
                lists[i] = got?.Data;
                if (got?.Data == null) Log.Write("shape builder: services list not read for a line: " + (got?.Problem ?? "no granite cell"));
            }
            var plan = SbServices.Put(items, ids, names, have, i => lists.TryGetValue(i, out var l) ? l : null, i => i < cells.Count ? cells[i]?.BracketId : null, CheckTotal, map);
            // round 11: the marked sandblast designs (other faces) and etchings, after the Starburst rows (SbArt)
            SbArt.Put(items, ids, names, dcNameOf, found?.Art, i => lists.TryGetValue(i, out var l) ? l : null, i => i < cells.Count ? cells[i]?.BracketId : null, CheckTotal, plan, artConfig ?? new SbArt.Config());
            // owner, 2026-12-09: the sandblast by the square foot ($151, minimum $280 said in the note) and the Custom Corner
            // ($350 said in the note) once per piece with an etching; DeepCarve prices both rows
            SbBlast.Put(items, ids, names, found?.Blast, found?.Art, found?.ArtUnmarked, i => lists.TryGetValue(i, out var l) ? l : null, i => i < cells.Count ? cells[i]?.BracketId : null, CheckTotal, plan, artConfig ?? new SbArt.Config());
            // owner, 2026-12-14 (band builder, answer 6): each sunk band by its running length in linear feet, a shape carved
            // band on its own service; DeepCarve prices both rows
            SbBands.Put(items, ids, names, found?.Bands, i => lists.TryGetValue(i, out var l) ? l : null, i => i < cells.Count ? cells[i]?.BracketId : null, CheckTotal, plan, artConfig ?? new SbArt.Config());
            plan.Said.AddRange(SbArt.Unmarked(found?.ArtUnmarked, ids.Take(items.Count).ToList(), names));
            plan.Said.AddRange(SbArt.Skipped(found?.ArtSkipped, ids.Take(items.Count).ToList(), names));   // inside a PowerClip or hidden (round 11 review)
            var problems = SbServices.Problems(clipped, have, unplaced, ids.Take(items.Count).ToList(), names, clippedLost);
            if (problems.Length > 0) plan.Said.Add(problems.Trim());
            // a piece whose faces are Starburst in the Shape Builder (the page sends the services its faces show) with none
            // seen on its face pages (never imported, or deleted): said, never left off quietly
            var wants = parts.Select(p => (IList<string>)((p["services"] as JArray)?.Where(x => x.Type == JTokenType.String).Select(x => (string)x).ToList() ?? new List<string>())).ToList();
            plan.Said.AddRange(SbServices.Missing(ids.Take(items.Count).ToList(), names, wants, have, clipped));
            if (plan.Added.Count > 0) Log.Write("shape builder: " + plan.Added.Count + " service line(s) put on the quote (" + string.Join(", ", plan.Added.Select(a => a.Service + " on line " + (a.Line + 1))) + ")");
            return plan;
        }

        /// <summary>The parts of the quote.send arguments, in the order of the lines (Items leaves none out when nothing was refused).</summary>
        private static List<JObject> PartsOf(JObject args)
        {
            var parts = (args?["parts"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            if (parts.Count == 0) parts.Add(args ?? new JObject());
            return parts;
        }

        private static async Task<List<SbFinishing.Built>> FinishingAsync(JObject args, Func<int, string> dcNameOf, Func<int, string> dcIdOf, JArray items, List<SbSiteBook.StoneCell> cells,
                                                                          SbServices.Found found = null, SbArt.Config artConfig = null, Pricing.PricingMap map = null)
        {
            var parts = PartsOf(args);
            var ids = SbArt.PartIds(parts);
            var built = new List<SbFinishing.Built>();
            for (int i = 0; i < items.Count; i++)
            {
                var part = i < parts.Count ? parts[i] : null;
                // round 14: each line in its own piece's item type (an assembly's base is priced as a base)
                string dcName = dcNameOf?.Invoke(i), dcId = dcIdOf?.Invoke(i);
                var wants = SbFinishing.Map(dcName, part, map);
                var b = new SbFinishing.Built();
                // owner, 2026-12-08: "It should send everything that is not standard": standard faces stay off the quote (the page
                // no longer sends them); the setting shapebuilder.quote.standardFaces = true lets them through again
                if (!StandardFacesOn())
                    foreach (var w in wants.Where(x => x.Standard).ToList()) { wants.Remove(w); b.Quiet.Add((w.Key, "standard faces are off in Settings")); }
                // round 11: a piece with a marked etching or sandblast design may get DeepCarve's $0 Etched / Sandblast Design
                bool art = (artConfig == null || artConfig.Markers) && i < ids.Count && SbArt.Any(found?.Art, ids[i], ids);
                if (wants.Count > 0 || art)
                {
                    var cell = i < cells.Count ? cells[i] : null;
                    var rates = cell?.StoneId == null ? null : await SbPricing.GetAsync(SbPricing.Paths["finish-rates"], SbPricing.LineQuery(cell.StoneId, dcId), false);
                    if (rates?.Data == null)
                        foreach (var w in wants) b.Hold(w, w.Why ?? ((rates?.Problem ?? "DeepCarve's finishing list could not be read.").TrimEnd('.') + ": add it on the quote in DeepCarve."));
                    else
                    {
                        if (art) wants.AddRange(SbArt.MarkerWants(found?.Art, ids[i], ids, rates.Data, artConfig));
                        var quiet = b.Quiet;
                        b = SbFinishing.Build(wants, rates.Data, dcId, cell.BracketId, CheckTotal, dcName);
                        b.Quiet.InsertRange(0, quiet);
                        // a $0 marker DeepCarve did not take is never an Add in DeepCarve line on the page
                        b.NotSent.RemoveAll(x => SbArt.IsMarkerKey(x.Key));
                    }
                }
                PutFinishing(items[i] as JObject, b);
                built.Add(b);
                // owner, 2026-12-08 (quote Q-2189-26-0002 "2 lines, 0 finishing"): each line says what was asked and why
                // anything was held back, so "nothing asked" and "asked but refused" can be told apart in the log
                Log.Write(FinishingLine(i, dcName, part, b, cell: i < cells.Count ? cells[i] : null));
            }
            return built;
        }

        /// <summary>
        /// One log line for a quote line's finishing (owner, 2026-12-08): its item type, how many finishing rows the page
        /// asked for (and how many of them were standard faces), how many went on and each one held back with its builder
        /// key and reason (builder keys and DeepCarve names only, never a customer's data). Pure (SbFinishingSelfTest).
        /// </summary>
        internal static string FinishingLine(int line, string dcName, JObject part, SbFinishing.Built b, SbSiteBook.StoneCell cell = null)
        {
            var asks = (part?["finishing"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            int std = asks.Count(a => a["standard"]?.Type == JTokenType.Boolean && (bool)a["standard"]);   // a bad value never stops the quote (review, 2026-12-08)
            var s = "shape builder: quote line " + (line + 1) + " (" + (string.IsNullOrEmpty(dcName) ? "no item type" : dcName) + "): "
                    + asks.Count + " finishing asked" + (std > 0 ? " (" + std + " standard)" : "") + ", " + (b?.Keys.Count ?? 0) + " put on, " + (b?.NotSent.Count ?? 0) + " held back";
            if (cell != null && cell.StoneId == null && asks.Count > 0) s += " (no DeepCarve stone id for this line, so no finishing list)";
            string Why(string w) => (w ?? "").Replace(": add it on the quote in DeepCarve.", "");
            if (b != null && b.NotSent.Count > 0) s += ": " + string.Join("; ", b.NotSent.Take(20).Select(x => (x.Key ?? "?") + " - " + Why(x.Why)));
            if (b != null && b.Quiet.Count > 0) s += "; left off quietly (standard faces, no charge): " + string.Join("; ", b.Quiet.Take(20).Select(x => (x.Key ?? "?") + " - " + Why(x.Why)));
            return s;
        }

        /// <summary>Owner, 2026-12-08: "It should send everything that is not standard": standard faces stay off the quote unless the setting turns them on.</summary>
        internal static bool StandardFacesOn()
        {
            try { return ToolSettings.Flag("shapebuilder.quote.standardFaces", false); } catch { return false; }
        }

        /// <summary>
        /// The piece's finishing entries put on its line as a COPY (round 6 review): rows kept from the site are added to the
        /// line's list later, and must never grow the builder's own list (Built.Entries), whose count says which rows are the
        /// add-on's. Pure (SbFinishingSelfTest).
        /// </summary>
        internal static void PutFinishing(JObject item, SbFinishing.Built b)
        {
            if (item != null) item["finishing"] = (JArray)(b?.Entries ?? new JArray()).DeepClone();
        }

        // the sides that are on in a finishing row: true, 1, "true" or "1" (a side read back as text "1" counts as on, so
        // Keep never bills a side twice because of the way it was read back)
        private static List<string> SidesOf(JObject f)
        {
            return new[] { "top", "bottom", "left", "right", "front", "back" }.Where(s =>
            {
                var v = f?[s];
                if (v == null) return false;
                if (v.Type == JTokenType.Boolean) return (bool)v;
                if (v.Type == JTokenType.Integer) return (long)v != 0;
                var t = ((string)v ?? "").Trim();
                return t == "1" || t.Equals("true", StringComparison.OrdinalIgnoreCase);
            }).ToList();
        }

        // the finishing signatures of the lines as sent (kept with the quote link for the next revision): the add-on's own
        // rows only (the first Keys.Count of each line; rows kept from the site come after them)
        internal static JArray SentSigs(JArray items, List<SbFinishing.Built> built)
        {
            var all = new JArray();
            for (int i = 0; i < items.Count; i++)
            {
                var fin = items[i]["finishing"] as JArray ?? new JArray();
                int mine = i < built.Count ? built[i].Keys.Count : 0;
                all.Add(new JArray(fin.OfType<JObject>().Take(mine).Select(f => (JToken)SbFinishing.Sig(f))));
            }
            return all;
        }

        // the builder lines not sent, with their reason (Add in DeepCarve on the page)
        private static List<object> NotSentOf(List<SbFinishing.Built> built)
            => built.SelectMany(b => b.NotSent).Select(x => (object)new { key = x.Key, why = x.Why }).ToList();

        // the service-fill rows put on the quote (line number from 1, service name, quantity 1 per piece since round 8, and
        // DeepCarve's total once its 409 answer gave one: round 7, batch sb), for the page
        private static List<object> ServicesOf(SbServices.Plan svc, JArray items, bool priced)
            => SbServices.Rows(items, svc, priced);

        // the 409 price check, then the same body with DeepCarve's totals
        private static async Task<(Answer Done, JObject Body, bool Checked)> PriceThenSendAsync(HttpMethod method, string path, JObject body, JArray items, string what, double weight = 0)
        {
            // the first call must be answered 409 and save nothing: only the impossible total goes (never a total that could match)
            if (!SafeCheckBody(items)) throw new ToolStop("The price check was not safe to send (a line had a price already). Nothing was sent.");
            SbSiteBook.Totals(body, items, weight);
            var first = await CallAsync(method, path, body);
            if (first.Status >= 200 && first.Status < 300) return (first, body, false);    // saved without the price check (should not happen)
            if (first.Status != 409) throw new ToolStop(SiteError(first.Status, first.Text, what));
            var current = SbSiteBook.CurrentLines(first.Body);
            if (current == null || !SbSiteBook.FillTotals(items, current))
            {
                Log.Write("shape builder: quote price check answered 409 without readable line prices");
                throw new ToolStop("DeepCarve's price answer could not be read. Nothing was saved.");
            }
            SbSiteBook.Totals(body, items, weight);
            var second = await CallAsync(method, path, body);
            if (second.Status < 200 || second.Status >= 300) throw new ToolStop(SiteError(second.Status, second.Text, what));
            return (second, body, true);
        }

        private static async Task<object> MakeAsync(JObject args, string key, JArray items, List<SbFinishing.Built> built, SbServices.Plan svc, Pricing.QuoteNote.Inputs noteIn = null)
        {
            // the funeral home or retailer and its contact picked at the press (round 7, batch cp): refused before any call that writes
            var customer = args["customer"] as JObject;
            var who = await SbCustomers.ResolveAsync(SbSiteBook.Str(customer, "org"), SbSiteBook.Str(customer, "contact"));
            // ids only, so the window opens with them next time; no contact (round 8, nc: a funeral home with none) keeps null
            SbCustomers.Keep(key, who.Org.Id, who.Contact?.Id);
            var piece = ((string)args["name"] ?? "").Trim();
            var stone = ((string)args["stone"] ?? "").Trim();
            var reference = QuoteReference(piece, stone);
            // a quote for this stone made from another PC (or one this PC no longer remembers): change that one on the
            // site instead of making a second. The list is read only; when it cannot be read the quote is made as before.
            try
            {
                var shortId = stone.Length > 8 ? stone.Substring(0, 8) : stone;
                var list = await CallAsync(HttpMethod.Get, QuotingPath + "?page=1&limit=100&search=" + Uri.EscapeDataString(shortId), null);
                if (list.Status >= 200 && list.Status < 300 && SameQuote(list.Body, reference, LinkedQuotes("")) is string already)
                    throw new ToolStop("Quote " + already + " is already on the DeepCarve site for this stone. Change it there. Nothing was sent.");
                if (list.Status < 200 || list.Status >= 300) Log.Write("shape builder: quote list not read before making a quote (" + list.Status + ")");
            }
            catch (ToolStop) { throw; }
            catch (Exception ex) { Log.Write("shape builder: quote list not read before making a quote: " + ex.GetType().Name); }
            var body = new JObject
            {
                ["fk_organization_id"] = null,
                ["fk_client_org_user_id"] = null,
                ["reference_name"] = reference,
                ["client_name"] = null,
                ["client_email"] = null,
                ["pending_documents"] = new JArray()
            };
            // the picked organization, contact, "fname lname" and e-mail (the contact's, else the organization's). Making a quote
            // e-mails nobody (only "Save quote", never "Save and send").
            SbCustomers.Fill(body, who.Org, who.Contact, who.Name, who.Email);
            var (done, sent, checkedFirst) = await PriceThenSendAsync(HttpMethod.Post, QuotingPath, body, items, "quote", SbSiteBook.ItemsWeight(items) ?? 0);
            if (checkedFirst) SbServices.SayPrices(items, svc);   // "Starburst on Die: $350.00 (DeepCarve's price)." (round 8)
            var (quoteNo, version) = SbSiteBook.Created(done.Body);
            if (quoteNo == null) throw new ToolStop("DeepCarve saved the quote but did not say its number. Find it under Active Quotes on the DeepCarve site.");
            bool kept = Keep(key, new Link { QuoteNo = quoteNo, Version = version, Sent = SentSigs(items, built), Svc = SbServices.Sigs(items, svc), Ids = new JArray(SbArt.PartIds(PartsOf(args))) });
            int sentCount = built.Sum(b => b.Keys.Count), notSent = built.Sum(b => b.NotSent.Count);
            Log.Write("shape builder: quote " + quoteNo + " made (" + items.Count + " lines, " + sentCount + " finishing)" + (kept ? "" : ", link not remembered"));
            var note = checkedFirst ? svc.Note + FinishNote(sentCount, notSent) : "DeepCarve saved quote " + quoteNo + " without checking its price: open it on the DeepCarve site and check the total. " + svc.Note + FinishNote(sentCount, notSent);
            if (!kept) note = NotRemembered(quoteNo) + " " + note;
            // the details note, after the 2xx and Keep; its failure never fails the quote (docs\Pricing-Docker-Plan.md E4)
            if (noteIn != null && await Pricing.QuoteNote.SendAsync(quoteNo, version, noteIn, true) is string noNote) note = note.TrimEnd() + " " + noNote;
            return JObject.FromObject(new
            {
                quote = quoteNo, version, made = true, status = "Draft",
                total = SbSiteBook.Num(sent["list_price"]),
                // DeepCarve's prices only when they came from its 409 answer (a save without the check gives none)
                parts = checkedFirst ? PartTotals(args, items) : new List<object>(),
                finishing = checkedFirst ? FinishTotals(items, built) : new List<object>(),
                notSent = NotSentOf(built),
                services = ServicesOf(svc, items, checkedFirst),
                remembered = kept,
                note
            });
        }

        /// <summary>
        /// The site's rows put back on the new lines (Keep): finishing and services as DeepCarve gave them, each with the
        /// price check's -1 so DeepCarve prices them again; a price adjustment keeps its own value. A list of adjustments
        /// apart from the services cannot be sent back (its shape is unknown): false then, and nothing is added. A site finishing
        /// row with the same group and finish as one this stone sends now on that line is left off (<paramref name="same"/>
        /// counts them): it may be the add-on's own row read back in another form, and keeping it would bill it twice. The same
        /// for a site service row with the name of a service this stone sends now on that line (the Starburst service, round 6
        /// batch s1; <paramref name="sameSvc"/> counts them). Pure (SbQuoteSelfTest).
        /// </summary>
        internal static bool KeepExtras(JArray items, List<SbSiteBook.Extra> extras) => KeepExtras(items, extras, out _, out _);

        internal static bool KeepExtras(JArray items, List<SbSiteBook.Extra> extras, out int same) => KeepExtras(items, extras, out same, out _);

        internal static bool KeepExtras(JArray items, List<SbSiteBook.Extra> extras, out int same, out int sameSvc)
            => KeepExtras(items, extras, out same, out sameSvc, out _, out _);

        /// <summary>
        /// Keep, telling apart (round 6 review) a site finishing row with the same group and finish as one sent now: it is
        /// "the same" (left off, <paramref name="same"/>) only when its sides are all among the sides sent now and its quantity
        /// is no larger. A row that also has other sides is kept for those other sides only (<paramref name="otherSides"/>);
        /// one with no other sides but a larger quantity is kept whole as its own row (<paramref name="larger"/>), and the note
        /// asks for a check on the site. A row on other sides only is simply kept.
        /// </summary>
        internal static bool KeepExtras(JArray items, List<SbSiteBook.Extra> extras, out int same, out int sameSvc, out int otherSides, out int larger)
            => KeepExtras(items, extras, out same, out sameSvc, out otherSides, out larger, out _);

        /// <summary>
        /// Round 11 review: a site service row with the name of a sandblast or etching service this stone sends now (a count
        /// or square inches, not a service fill) is "the same" only when its quantity is no larger than the one sent; a larger
        /// one is kept as its own row (<paramref name="largerSvc"/>) and the note asks for a check on the site, as for finishing.
        /// A service fill (Starburst, one per piece) keeps the round 6 rule: the same name is the same service.
        /// </summary>
        internal static bool KeepExtras(JArray items, List<SbSiteBook.Extra> extras, out int same, out int sameSvc, out int otherSides, out int larger, out int largerSvc)
        {
            same = 0; sameSvc = 0; otherSides = 0; larger = 0; largerSvc = 0;
            if (extras.Any(x => x.Kind == "adjustment-list" || x.Line >= items.Count)) return false;
            // the group, finish, sides and quantity of each line's own entries, read before any site row is added
            var own = items.Select(it => ((it?["finishing"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                                            .Select(f => (G: SbSiteBook.Str(f, "group_name"), T: SbSiteBook.Str(f, "type_name"), S: SidesOf(f), Q: SbSiteBook.Num(f["quantity"]) ?? 1)).ToList()).ToList();
            // the names of each line's own services (the add-on's: Starburst), read before any site row is added
            var ownSvc = items.Select(it => SbSiteBook.Priced(it?["service"] as JArray)
                                               .Select(s => (N: SbSiteBook.Str(s, "service_type_name", "group_name", "service_group_name"), Q: SbSiteBook.Num(s["quantity"]) ?? 1))
                                               .Where(o => o.N != null).ToList()).ToList();
            foreach (var x in extras)
            {
                var match = x.Kind != "finishing" ? null
                    : own[x.Line].Where(o => SbSiteBook.SameName(o.G, SbSiteBook.Str(x.Row, "group_name")) && SbSiteBook.SameName(o.T, SbSiteBook.Str(x.Row, "type_name"))).ToList();
                if (match != null && match.Count > 0)
                {
                    var xs = SidesOf(x.Row);
                    var os = new HashSet<string>(match.SelectMany(o => o.S));
                    var others = xs.Where(s => !os.Contains(s)).ToList();
                    double xq = SbSiteBook.Num(x.Row["quantity"]) ?? 1, oq = match.Max(o => o.Q);
                    if (others.Count == 0 && xq <= oq) { same++; continue; }
                    if (others.Count > 0 && others.Count < xs.Count)
                    {
                        // kept for its other sides only: the sides sent now are not billed twice
                        var part = (JObject)x.Row.DeepClone();
                        foreach (var s in xs.Where(os.Contains)) part[s] = false;
                        part["total_price"] = CheckTotal;
                        if (!(items[x.Line]["finishing"] is JArray fl)) items[x.Line]["finishing"] = fl = new JArray();
                        fl.Add(part);
                        otherSides++;
                        continue;
                    }
                    if (others.Count == 0) larger++;   // a larger quantity on the same sides: kept whole, and said
                }
                var svcMatch = x.Kind != "service" ? null
                    : ownSvc[x.Line].Where(o => new[] { "service_type_name", "group_name", "service_group_name" }.Any(k => SbSiteBook.SameName(o.N, SbSiteBook.Str(x.Row, k)))).ToList();
                if (svcMatch != null && svcMatch.Count > 0)
                {
                    double xq = SbSiteBook.Num(x.Row["quantity"]) ?? 1;
                    if (svcMatch.Any(o => SbServices.IsFillService(o.N)) || xq <= svcMatch.Max(o => o.Q) + 1e-9)
                    {
                        sameSvc++;
                        continue;
                    }
                    largerSvc++;   // a larger count or square inches of the same service: kept whole, and said
                }
                var row = (JObject)x.Row.DeepClone();
                if (x.Kind != "adjustment") row["total_price"] = CheckTotal;
                var name = x.Kind == "finishing" ? "finishing" : "service";
                if (!(items[x.Line][name] is JArray list)) items[x.Line][name] = list = new JArray();
                list.Add(row);
            }
            return true;
        }

        /// <summary>
        /// Keep, for the rows this PC sent that were deleted on the site (SbSiteBook.SiteRemoved): each is taken off its line
        /// (finishing: from the line and from the builder's own list, so the price lines still match; a service: from the line
        /// and the plan). The builder lines of a finishing row taken off are returned for the page, with the reason (they show
        /// Add in DeepCarve with it). Later rows first, so the row numbers stay right. Pure (SbFinishingSelfTest).
        /// </summary>
        internal static List<object> TakeOffGone(JArray items, List<SbFinishing.Built> built, SbServices.Plan svc, List<SbSiteBook.Gone> gone, string quoteNo)
        {
            var off = new List<object>();
            foreach (var g in (gone ?? new List<SbSiteBook.Gone>()).OrderByDescending(x => x.Row))
            {
                if (g.Line < 0 || g.Line >= (items?.Count ?? 0)) continue;
                if (g.Kind == "service") { SbServices.TakeOff(items, svc, g.Line, g.Row); continue; }
                var b = g.Line < (built?.Count ?? 0) ? built[g.Line] : null;
                if (b == null || g.Row >= b.Keys.Count || !(items[g.Line]["finishing"] is JArray fin) || g.Row >= fin.Count) continue;
                fin.RemoveAt(g.Row);
                var offWhy = "Removed on quote " + quoteNo + " in DeepCarve, so it was left off. Add it there if it is wanted.";
                foreach (var k in b.Keys[g.Row]) off.Add(new { key = k, why = offWhy });
                b.Keys.RemoveAt(g.Row);
                if (g.Row < b.Entries.Count) b.Entries.RemoveAt(g.Row);
                // the quote note's record of where each builder line went follows the rows (review, 2026-12-09): the row taken
                // off is held back with the reason, the rows after it move up one
                foreach (var p in b.Placed)
                {
                    if (p.Entry == g.Row) { p.Entry = -1; p.Why = offWhy; }
                    else if (p.Entry > g.Row) p.Entry--;
                }
            }
            return off;
        }

        /// <summary>
        /// The words when the stone's pieces and the quote's lines no longer match (round 14: a piece was added to or removed
        /// from the assembly after it was quoted). Lines are never added to or taken off a quote from here (the line ids are
        /// copied by place, SbSiteBook.CopyLineIds), so the owner changes the quote on the site. Pure (SbQuoteSelfTest).
        /// </summary>
        // round 14 review: a one-piece stone keeps the old words (it has no pieces to add or remove in the Shape Builder);
        // only an assembly is told that a piece was added or removed
        internal static string LineCountRefusal(int pieces, int lines, string quoteNo)
            => (pieces == 1 ? "This stone now has " : "A piece was added or removed: this stone now has ") + pieces + (pieces == 1 ? " piece" : " pieces") + " and quote " + quoteNo + " has " + lines +
               (lines == 1 ? " line" : " lines") + ". Change the quote on the DeepCarve site. Nothing was changed.";

        /// <summary>
        /// The words when the stone's pieces are not the quote's lines in the same order (round 14 review: Die, Base, Die 2
        /// quoted, then the Base removed and a new Base added: still 3 lines, but line 2 would get Die 2 and line 3 the Base).
        /// <paramref name="had"/>: the part ids kept when the quote was made (null: an older link, not checked). Null when
        /// they match. Pure (SbQuoteSelfTest).
        /// </summary>
        internal static string PieceOrderRefusal(JArray had, IList<string> now, string quoteNo)
        {
            if (had == null || now == null) return null;
            var was = had.Select(t => ((string)t ?? "").Trim()).ToList();
            if (was.Count == now.Count && was.SequenceEqual(now.Select(x => (x ?? "").Trim()), StringComparer.Ordinal)) return null;
            return "The pieces of this stone changed since quote " + quoteNo + " was made (a piece was removed and another added, so the lines no longer match the pieces). Change the quote on the DeepCarve site. Nothing was changed.";
        }

        private static async Task<object> ChangeAsync(JObject args, string key, Link link, JArray items, List<SbFinishing.Built> built, SbServices.Plan svc, Pricing.QuoteNote.Inputs noteIn = null)
        {
            // round 7 review: a line whose services list could not be read gets no Starburst row, and the add-on's earlier row
            // would be taken off the quote with no question: refused before anything is read or changed
            var lost = SbServices.WouldDrop(svc, link.Svc);
            if (lost >= 0)
                throw new ToolStop("DeepCarve's service list could not be read" + (items.Count > 1 ? " for line " + (lost + 1) : "")
                                   + ", so quote " + link.QuoteNo + " was not changed: its Starburst would have come off. Press Request Quote again. Nothing was changed.");
            var q = Uri.EscapeDataString(link.QuoteNo);
            var head = await CallAsync(HttpMethod.Get, QuotingPath + "/" + q, null);
            if (head.Status == 404)
            {
                Keep(key, null);
                throw new ToolStop("Quote " + link.QuoteNo + " is no longer in DeepCarve. Press Request Quote again to make a new one.");
            }
            if (head.Status < 200 || head.Status >= 300) throw new ToolStop(SiteError(head.Status, head.Text, "quote"));
            var info = head.Body?["data"] as JObject ?? head.Body as JObject;
            var status = SbSiteBook.Str(info, "status");
            if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
                throw new ToolStop("Quote " + link.QuoteNo + " is " + (SbSiteBook.QuoteWord(status) ?? "not a draft").ToLowerInvariant() + " in DeepCarve, so it is not changed from here. Change it on the DeepCarve site.");
            // the version this PC made must still be the quote's current, active version (a newer one made on the site is
            // the one the family gets; it is not switched to, because its lines may have site edits)
            var stale = VersionRefusal(info, link.QuoteNo, link.Version);
            if (stale != null) throw new ToolStop(stale);

            var path = QuotingPath + "/" + q + "/versions/" + link.Version;
            var ver = await CallAsync(HttpMethod.Get, path, null);
            if (ver.Status < 200 || ver.Status >= 300) throw new ToolStop(SiteError(ver.Status, ver.Text, "quote"));
            var have = SbSiteBook.VersionItems(ver.Body);
            if (have == null) throw new ToolStop("DeepCarve's answer for quote " + link.QuoteNo + " could not be read. Nothing was changed.");
            if (have.Count != items.Count) throw new ToolStop(LineCountRefusal(items.Count, have.Count, link.QuoteNo));
            // round 14 review: the same count is not enough, the lines must still be the same pieces in the same order
            var nowIds = SbArt.PartIds(PartsOf(args));
            var moved = PieceOrderRefusal(link.Ids, nowIds, link.QuoteNo);
            if (moved != null) throw new ToolStop(moved);
            if (link.Ids == null) link.Ids = new JArray(nowIds);   // an older link: the ids from now on
            // finishing, services or adjustments added on the site (owner answer 5): ask each time whether to keep or replace
            // them. The first answer asks (nothing is changed); the page calls again with the user's choice for these rows.
            var extras = SbSiteBook.SiteExtras(have, link.Sent, link.Svc);
            // rows this PC sent that were deleted on the site and that this revision would put back (round 6 review): asked
            // about with the added rows; Keep leaves them off, Replace sends them
            var gone = SbSiteBook.SiteRemoved(have, link.Sent, link.Svc, items, built.Select(b => b.Keys.Count).ToList(), svc.Count);
            int keptRows = 0, sameRows = 0, sameSvc = 0, otherSides = 0, larger = 0, largerSvc = 0;
            var keptOff = new List<SbSiteBook.Gone>();
            var offKeys = new List<object>();
            bool replaced = false;
            if (extras.Count > 0 || gone.Count > 0)
            {
                var sig = SbSiteBook.ExtrasSig(extras) + (gone.Count == 0 ? "" : ";" + string.Join(";", gone.Select(g => "removed:" + g.Kind + ":" + g.Words)));
                var choice = ((string)args["siteExtras"] ?? "").Trim().ToLowerInvariant();
                if ((choice != "keep" && choice != "replace") || (string)args["extrasSig"] != sig)
                    return JObject.FromObject(new { ask = true, quote = link.QuoteNo, extras = extras.Select(x => x.Words).ToList(), removed = gone.Select(g => g.Words).ToList(), extrasSig = sig });
                if (choice == "keep")
                {
                    if (extras.Any(x => x.Kind == "adjustment-list"))
                        throw new ToolStop("Quote " + link.QuoteNo + " has a discount or other adjustment added in DeepCarve that cannot be kept from here. Change the quote on the DeepCarve site, or press Request Quote and choose Replace. Nothing was changed.");
                    // the rows deleted on the site come off first (KeepExtras reads each line's own rows)
                    keptOff = gone;
                    offKeys = TakeOffGone(items, built, svc, gone, link.QuoteNo);
                    if (!KeepExtras(items, extras, out sameRows, out sameSvc, out otherSides, out larger, out largerSvc))
                        throw new ToolStop("Quote " + link.QuoteNo + " has a discount or other adjustment added in DeepCarve that cannot be kept from here. Change the quote on the DeepCarve site, or press Request Quote and choose Replace. Nothing was changed.");
                    keptRows = extras.Count - sameRows - sameSvc;
                }
                else replaced = true;
            }
            // the line ids of the version, in its order, so the lines are changed and not added
            SbSiteBook.CopyLineIds(items, have);
            // only { items, total_weight, net_price, list_price } (QuoteIntegration section 4, step 5); the weight from the item
            // type's formula at the new size, else the version's own weight
            var vdata = ver.Body?["data"] as JObject ?? ver.Body as JObject;
            double weight = SbSiteBook.ItemsWeight(items) ?? SbSiteBook.Num(vdata?["total_weight"]) ?? 0;
            var body = new JObject();
            var (_, sent, checkedFirst) = await PriceThenSendAsync(HttpMethod.Put, path, body, items, "change to the quote", weight);
            if (checkedFirst) SbServices.SayPrices(items, svc);   // DeepCarve's price of the Starburst in the note (round 7, batch sb)
            link.Sent = SentSigs(items, built);
            link.Svc = SbServices.Sigs(items, svc);
            // a row kept off (deleted on the site) stays in the signatures, so the next revision asks about it again; a service
            // is marked "svc-off" (round 7 review), so a Starburst the user adds by hand later is never taken for it (TakeOwn)
            foreach (var g in keptOff)
                if ((g.Kind == "service" ? link.Svc : link.Sent)[g.Line] is JArray sigs)
                    sigs.Add(g.Kind == "service" ? SbServices.OffSig(g.Sig) : g.Sig);
            bool remembered = Keep(key, link);   // the time and this revision's finishing signatures
            int sentCount = built.Sum(b => b.Keys.Count), notSent = built.Sum(b => b.NotSent.Count);
            Log.Write("shape builder: quote " + link.QuoteNo + " version " + link.Version + " changed (" + items.Count + " lines, " + sentCount + " finishing"
                      + (extras.Count == 0 && gone.Count == 0 ? "" : replaced ? ", " + extras.Count + " site rows replaced, " + gone.Count + " removed rows put back"
                         : ", " + keptRows + " site rows kept (" + otherSides + " for their other sides only, " + larger + " with a larger number, " + largerSvc + " services with a larger number), " + sameRows + " left off as the same finishing, " + sameSvc + " as the same service, " + keptOff.Count + " removed rows kept off")
                      + (remembered ? "" : ", link not remembered") + ")");
            var said = "";
            if (replaced)
                said = (extras.Count > 0 ? "The rows added in DeepCarve were replaced. " : "")
                       + (gone.Count > 0 ? "The rows removed in DeepCarve were put back. " : "");
            else if (extras.Count > 0 || gone.Count > 0)
                said = (keptRows > 0 ? "The rows added in DeepCarve were kept. " : "")
                       + (otherSides == 0 ? "" : otherSides == 1 ? "1 finishing row added in DeepCarve also has sides this stone sends, so it was kept for its other sides only. "
                                                                 : otherSides + " finishing rows added in DeepCarve also have sides this stone sends, so they were kept for their other sides only. ")
                       + (larger == 0 ? "" : larger == 1 ? "1 finishing row added in DeepCarve is the same finishing this stone sends but in a larger number, so it was kept as its own row: check on the DeepCarve site that it is not billed twice. "
                                                         : larger + " finishing rows added in DeepCarve are the same finishing this stone sends but in a larger number, so they were kept as their own rows: check on the DeepCarve site that they are not billed twice. ")
                       + (largerSvc == 0 ? "" : largerSvc == 1 ? "1 service added in DeepCarve is the same service this stone sends but in a larger number, so it was kept as its own row: check on the DeepCarve site that it is not billed twice. "
                                                               : largerSvc + " services added in DeepCarve are the same services this stone sends but in a larger number, so they were kept as their own rows: check on the DeepCarve site that they are not billed twice. ")
                       + (sameRows == 0 ? "" : sameRows == 1 ? "1 finishing row added in DeepCarve is the same finishing this stone sends, so it was not added twice. "
                                                             : sameRows + " finishing rows added in DeepCarve are the same finishing this stone sends, so they were not added twice. ")
                       + (sameSvc == 0 ? "" : sameSvc == 1 ? "1 service added in DeepCarve is the same service this stone sends, so it was not added twice. "
                                                           : sameSvc + " services added in DeepCarve are the same services this stone sends, so they were not added twice. ")
                       + (keptOff.Count == 0 ? "" : "Left off, as removed in DeepCarve: " + string.Join("; ", keptOff.Select(g => g.Words)) + ". ");
            if (!remembered) said = "This PC could not remember what was sent; the next revision may ask about rows it sent itself. " + said;
            said += svc.Note + FinishNote(sentCount, notSent);
            // the details note for this revision, after the 2xx and Keep; its failure never fails the change (E4)
            if (noteIn != null && await Pricing.QuoteNote.SendAsync(link.QuoteNo, link.Version, noteIn, false) is string noNote) said = said.TrimEnd() + " " + noNote;
            return JObject.FromObject(new
            {
                quote = link.QuoteNo, version = link.Version, made = false, status = "Draft",
                total = SbSiteBook.Num(sent["list_price"]),
                parts = checkedFirst ? PartTotals(args, items) : new List<object>(),
                finishing = checkedFirst ? FinishTotals(items, built) : new List<object>(),
                notSent = NotSentOf(built).Concat(offKeys).ToList(),
                services = ServicesOf(svc, items, checkedFirst),
                note = checkedFirst ? said : "DeepCarve changed quote " + link.QuoteNo + " without checking its price: check the total on the DeepCarve site. " + said
            });
        }
    }
}
