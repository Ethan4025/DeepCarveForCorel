using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The quote's customer (round 7, batch cp; owner answer 4; docs\QuoteIntegration-2026-12-07.md section 16): before a NEW
    /// quote is made, the Shape Builder page asks which funeral home or retailer it is for, and which contact there, from the
    /// same two lists the site's New Quote screen reads:
    ///  - GET /api/admin/organizations: { data: [ { organization_id, organization_name, email_id, city, state, is_active ... } ] }
    ///    (only active ones are shown);
    ///  - GET /api/user/byOrganizationParentId?parent_org_id=&lt;the shop's org id&gt;&amp;page=N&amp;limit=50:
    ///    { page, limit, count, data: [ { organization_id, org_user_id, fname, lname, email, role_name ... } ] } (paged 50 at a time).
    /// The pick fills the quote's create body: fk_organization_id, fk_client_org_user_id, client_name "fname lname", client_email
    /// (the contact's e-mail, else the organization's; none: refused plainly). Both lists are read only (GET), and only when the
    /// user presses Request Quote for a stone that has no quote yet; never on a timer or in a CorelDRAW event.
    /// Privacy: names and e-mails stay in memory for the quote being made. The page gets names (to choose from) but never an
    /// e-mail, only whether there is one. This PC remembers only the picked ids (shapebuilder.quoteCustomers in tools.json): per
    /// stone (the quote link's key; a stone on an order makes no quote, so "per order" is per stone), plus the last pick, so the
    /// window opens with them chosen. Nothing about a customer is ever written to the log.
    /// Round 8, batch nc (owner answer 3, 2026-12-08): a funeral home or retailer with NO contact in DeepCarve is usable. The
    /// quote then gets the organization's own name as client_name and its email_id as client_email, fk_organization_id set,
    /// and fk_client_org_user_id null (the form the proven create body already sent; QuoteIntegration sections 3 and 4). The
    /// page shows "No contact (use the funeral home)" for such an organization only; one WITH contacts still needs a contact.
    /// Refused only when there is no e-mail at all. The pick is remembered with contact null (ids only, as before).
    /// </summary>
    internal static class SbCustomers
    {
        internal const string PicksKey = "shapebuilder.quoteCustomers";
        internal const string LastKey = "last";
        internal const string OrgsPath = "/api/admin/organizations";
        internal const string ContactsPath = "/api/user/byOrganizationParentId";
        internal const int PageSize = 50;
        // 40 pages of 50 = 2,000 contacts: a stop for an answer that never ends, not a real limit (beta had a few hundred)
        internal const int MaxPages = 40;

        internal const string ChooseFirst = "Choose the funeral home or retailer this quote is for: press Request Quote again. Nothing was sent.";
        internal const string NoShop = "DeepCarve did not say which shop your account belongs to, so its contacts cannot be listed. Sign out of DeepCarve and in again. Nothing was sent.";
        internal const string NoneActive = "DeepCarve lists no active funeral home or retailer. Add one on the DeepCarve site, then press Request Quote again. Nothing was sent.";

        internal sealed class Org
        {
            public string Id, Name, Place;
            internal string Email;   // never sent to the page, never logged
        }

        internal sealed class Contact
        {
            public string Id, OrgId, Name, Role;
            internal string Email;   // never sent to the page, never logged
        }

        // the lists read for the window now open, kept in memory only (never on disk) so the pick can be filled in
        private static List<Org> _orgs;
        private static List<Contact> _contacts;
        private static string _shop;

        // ------------------------------------------------------------------ pure readers (SbQuoteSelfTest)

        /// <summary>is_active as the site gives it: true, 1, "1", "true", "yes" or "active". Missing or anything else: not active.</summary>
        internal static bool Active(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return false;
            if (t.Type == JTokenType.Boolean) return (bool)t;
            if (t.Type == JTokenType.Integer) return (long)t != 0;
            var s = t.Type == JTokenType.String ? ((string)t).Trim().ToLowerInvariant() : "";
            return s == "1" || s == "true" || s == "yes" || s == "active";
        }

        private static JArray Rows(JToken answer)
            => answer as JArray ?? answer?["data"] as JArray ?? (answer?["data"] as JObject)?["data"] as JArray ?? (answer?["data"] as JObject)?["rows"] as JArray;

        private static string Clean(string s) => string.IsNullOrWhiteSpace(s) ? null : string.Join(" ", s.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>The active organizations of the organizations answer, by name (a row with no id or name is left out). Pure.</summary>
        internal static List<Org> Orgs(JToken answer)
        {
            var list = new List<Org>();
            var rows = Rows(answer);
            if (rows == null) return null;
            foreach (var r in rows.OfType<JObject>())
            {
                if (!Active(r["is_active"])) continue;
                var id = SbSiteBook.Str(r, "organization_id");
                var name = Clean(SbSiteBook.Str(r, "organization_name"));
                if (id == null || name == null) continue;
                var city = Clean(SbSiteBook.Str(r, "city"));
                var state = Clean(SbSiteBook.Str(r, "state"));
                list.Add(new Org { Id = id.Trim(), Name = name, Place = city != null && state != null ? city + ", " + state : city ?? state, Email = Clean(SbSiteBook.Str(r, "email_id")) });
            }
            return list.OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.Place ?? "", StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>One page of the contacts answer (rows with no id or organization are left out); count is the answer's total, when given. Pure.</summary>
        internal static List<Contact> ContactsPage(JToken answer, out int rows, out int? count)
        {
            var list = new List<Contact>();
            var arr = Rows(answer);
            rows = arr?.Count ?? 0;
            var c = SbSiteBook.Num(answer?["count"] ?? (answer?["data"] as JObject)?["count"]);
            count = c == null ? (int?)null : (int)c.Value;
            if (arr == null) return null;
            foreach (var r in arr.OfType<JObject>())
            {
                var id = SbSiteBook.Str(r, "org_user_id");
                var org = SbSiteBook.Str(r, "organization_id");
                if (id == null || org == null) continue;
                var name = Clean(string.Join(" ", new[] { SbSiteBook.Str(r, "fname"), SbSiteBook.Str(r, "lname") }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim())));
                list.Add(new Contact { Id = id.Trim(), OrgId = org.Trim(), Name = name, Role = Clean(SbSiteBook.Str(r, "role_name")), Email = Clean(SbSiteBook.Str(r, "email")) });
            }
            return list;
        }

        /// <summary>
        /// Whether to read the next page of contacts: the last page was full, the total (when given) is not reached, and under
        /// MaxPages. The answer's count is taken as the total only when it is larger than the rows on that page (round 7
        /// review: whether count is the total or the page's own rows was never seen on beta; a count equal to a full page is
        /// read past, and a short or repeated page ends the reading). Pure.
        /// </summary>
        internal static bool MorePages(int page, int rowsThisPage, int got, int? count)
            => rowsThisPage >= PageSize && (count == null || count.Value <= rowsThisPage || got < count.Value) && page < MaxPages;

        /// <summary>
        /// Adds the page's contacts not in the list yet (by id; round 7 cp review: a site that ignores page= would otherwise
        /// list every contact up to 40 times). Returns how many were new: none means the pages repeat, so reading stops. Pure.
        /// </summary>
        internal static int AddNew(List<Contact> into, IEnumerable<Contact> page)
        {
            var have = new HashSet<string>(into.Select(c => c.Id ?? ""));
            int added = 0;
            foreach (var c in page ?? Enumerable.Empty<Contact>())
            {
                if (c == null || !have.Add(c.Id ?? "")) continue;
                into.Add(c);
                added++;
            }
            return added;
        }

        /// <summary>
        /// The quote's client from the pick: client_name "fname lname" (the organization's name when the contact has none) and
        /// client_email (the contact's, else the organization's). Refusal: why no quote can be made for it, else null. Pure.
        /// No contact (round 8, nc): allowed only for an organization with no contact in DeepCarve (orgHasContacts false); the
        /// client is then the organization itself (its name and e-mail), and no e-mail at all is refused.
        /// </summary>
        internal static (string Name, string Email, string Refusal) Client(Org org, Contact contact, bool orgHasContacts = true)
        {
            if (org == null) return (null, null, "That funeral home or retailer is not in DeepCarve's list any more. Press Request Quote again and choose again. Nothing was sent.");
            if (contact == null && !orgHasContacts)
            {
                var own = !string.IsNullOrWhiteSpace(org.Email) ? org.Email.Trim() : null;
                if (own == null) return (null, null, "DeepCarve has no contact and no e-mail for " + org.Name + ", and a quote needs an e-mail. Add one on the DeepCarve site. Nothing was sent.");
                return (org.Name, own, null);
            }
            if (contact == null || contact.OrgId != org.Id) return (null, null, "Choose a contact at " + org.Name + ". Nothing was sent.");
            var email = !string.IsNullOrWhiteSpace(contact.Email) ? contact.Email.Trim() : !string.IsNullOrWhiteSpace(org.Email) ? org.Email.Trim() : null;
            if (email == null) return (null, null, "DeepCarve has no e-mail for " + (contact.Name ?? "this contact") + " or for " + org.Name + ", and a quote needs one. Add one on the DeepCarve site. Nothing was sent.");
            return (contact.Name ?? org.Name, email, null);
        }

        /// <summary>
        /// Puts the pick on the quote's create body (the four client fields). No contact (round 8, nc): fk_client_org_user_id
        /// stays in the body as null, the form the proven create body sent (never left out, never 0). Pure.
        /// </summary>
        internal static void Fill(JObject body, Org org, Contact contact, string name, string email)
        {
            body["fk_organization_id"] = long.TryParse(org.Id, out var o) ? (JToken)o : org.Id;
            body["fk_client_org_user_id"] = contact == null ? JValue.CreateNull() : long.TryParse(contact.Id, out var u) ? (JToken)u : contact.Id;
            body["client_name"] = name;
            body["client_email"] = email;
        }

        /// <summary>What the page gets: names to choose from, whether there is an e-mail (never the e-mail itself). Pure.</summary>
        internal static JObject ForPage(List<Org> orgs, List<Contact> contacts, (string Org, string Contact) picked, bool capped)
        {
            var known = new HashSet<string>(orgs.Select(o => o.Id), StringComparer.Ordinal);
            return JObject.FromObject(new
            {
                orgs = orgs.Select(o => new { id = o.Id, name = o.Name, place = o.Place ?? "", email = !string.IsNullOrWhiteSpace(o.Email) }).ToList(),
                contacts = contacts.Where(c => known.Contains(c.OrgId)).OrderBy(c => c.Name ?? "", StringComparer.OrdinalIgnoreCase)
                                   .Select(c => new { id = c.Id, org = c.OrgId, name = c.Name ?? "(no name)", role = c.Role ?? "", email = !string.IsNullOrWhiteSpace(c.Email) }).ToList(),
                picked = new { org = picked.Org, contact = picked.Contact },
                capped
            });
        }

        /// <summary>The picks with this stone's (and the last) ids put in: ids only, never a name or an e-mail. Pure.</summary>
        internal static JObject Remember(JObject all, string key, string org, string contact)
        {
            var o = all == null ? new JObject() : (JObject)all.DeepClone();
            // no contact (round 8, nc: a funeral home with none) is kept as null
            var pick = new JObject { ["org"] = org, ["contact"] = string.IsNullOrWhiteSpace(contact) ? JValue.CreateNull() : (JToken)contact, ["at"] = DateTime.UtcNow.ToString("o") };
            if (!string.IsNullOrEmpty(key)) o[key] = pick;
            o[LastKey] = pick.DeepClone();
            return o;
        }

        /// <summary>The ids to choose when the window opens: this stone's own pick, else the last pick on this PC, else none. Pure.</summary>
        internal static (string Org, string Contact) Picked(JObject all, string key)
        {
            var p = (!string.IsNullOrEmpty(key) ? all?[key] as JObject : null) ?? all?[LastKey] as JObject;
            return (SbSiteBook.Str(p, "org"), SbSiteBook.Str(p, "contact"));
        }

        // ------------------------------------------------------------------ settings (ids only)

        private static JObject Picks()
        {
            try { return ToolSettings.Get<JObject>(PicksKey); }
            catch (Exception ex) { Log.Write("shape builder: quote customer picks not read: " + ex.GetType().Name); return null; }
        }

        /// <summary>Remembers the ids picked for the stone (and as the last pick). A failure is logged (no ids) and changes nothing else.</summary>
        internal static void Keep(string key, string org, string contact)
        {
            try
            {
                ToolSettings.Put(PicksKey, Remember(Picks(), key, org, contact));
                if (ToolSettings.LastSaveFailed) Log.Write("shape builder: quote customer pick not saved (settings file)");
            }
            catch (Exception ex) { Log.Write("shape builder: quote customer pick not kept: " + ex.GetType().Name); }
        }

        // ------------------------------------------------------------------ calls (read only)

        private static string ShopId() => AddonRuntime.Session?.Account?.OrgId;

        private static async Task ReadAsync()
        {
            var shop = ShopId();
            if (string.IsNullOrWhiteSpace(shop)) throw new ToolStop(NoShop);
            var head = await SbQuote.CallAsync(HttpMethod.Get, OrgsPath, null);
            if (head.Status == 403) throw new ToolStop("Your DeepCarve account may not list funeral homes and retailers, so a quote cannot be made from here. Ask your DeepCarve admin. Nothing was sent.");
            if (head.Status < 200 || head.Status >= 300) throw new ToolStop(SbQuote.SiteError(head.Status, head.Text, "list of funeral homes and retailers") + " Nothing was sent.");
            var orgs = Orgs(head.Body);
            if (orgs == null)
            {
                Log.Write("shape builder: organizations answer not read");
                throw new ToolStop("DeepCarve's list of funeral homes and retailers could not be read. Nothing was sent.");
            }
            var contacts = new List<Contact>();
            bool capped = false;
            for (int page = 1; ; page++)
            {
                var r = await SbQuote.CallAsync(HttpMethod.Get, ContactsPath + "?parent_org_id=" + Uri.EscapeDataString(shop.Trim()) + "&page=" + page + "&limit=" + PageSize, null);
                if (r.Status < 200 || r.Status >= 300) throw new ToolStop(SbQuote.SiteError(r.Status, r.Text, "list of contacts") + " Nothing was sent.");
                var one = ContactsPage(r.Body, out int rows, out int? count);
                if (one == null)
                {
                    Log.Write("shape builder: contacts answer not read (page " + page + ")");
                    throw new ToolStop("DeepCarve's list of contacts could not be read. Nothing was sent.");
                }
                if (AddNew(contacts, one) == 0 && page > 1) break;   // the same rows again: the last page was already read
                if (!MorePages(page, rows, contacts.Count, count))
                {
                    capped = page >= MaxPages && rows >= PageSize;
                    break;
                }
            }
            if (capped) Log.Write("shape builder: contacts list stopped at " + MaxPages + " pages");
            _orgs = orgs; _contacts = contacts; _shop = shop;
            Capped = capped;
        }

        private static bool Capped;

        /// <summary>
        /// quote.customers { stone } -> { orgs: [ { id, name, place, email } ], contacts: [ { id, org, name, role, email } ],
        /// picked: { org, contact }, capped } (email: true when DeepCarve has one; the address itself never goes to the page).
        /// Read only, when the user pressed Request Quote for a stone with no quote yet.
        /// </summary>
        public static async Task<object> ListAsync(JObject args)
        {
            if (!SbPricing.SignedIn) throw new ToolStop(SbQuote.SignedOutText);
            try
            {
                await ReadAsync();
                if (_orgs.Count == 0) throw new ToolStop(NoneActive);
                var key = SbQuote.StoneKeyOf((string)args?["stone"]);
                return ForPage(_orgs, _contacts, Picked(Picks(), key), Capped);
            }
            // round 7 cp review: the names and e-mails are not kept while the window is open (Cancel, a revision or an error
            // would leave them in memory). Use reads the lists again (ResolveAsync), which also checks the pick against them.
            finally { Forget(); }
        }

        /// <summary>
        /// The picked organization and contact, from the lists read for the window (read again when they are not in memory or
        /// were read for another shop). Throws ToolStop with a plain refusal. Never logs a name or an e-mail.
        /// No contact id (round 8, nc): allowed only when the lists show no contact at that organization; Contact is then null.
        /// </summary>
        internal static async Task<(Org Org, Contact Contact, string Name, string Email)> ResolveAsync(string orgId, string contactId)
        {
            if (string.IsNullOrWhiteSpace(orgId)) throw new ToolStop(ChooseFirst);
            if (_orgs == null || _contacts == null || _shop != ShopId()) await ReadAsync();
            var (org, contact, name, email, no) = Resolve(_orgs, _contacts, Capped, orgId, contactId);
            if (no != null) throw new ToolStop(no);
            return (org, contact, name, email);
        }

        /// <summary>
        /// ResolveAsync's choice from the lists already read. A contact id must be a contact of that organization (as before).
        /// No contact id: the organization must have no contact in the lists, and the contact list must not have stopped at
        /// MaxPages (then a missing contact may just be unread, so no contact is refused). Pure (SbCustomersSelfTest).
        /// </summary>
        internal static (Org Org, Contact Contact, string Name, string Email, string Refusal) Resolve(List<Org> orgs, List<Contact> contacts, bool capped, string orgId, string contactId)
        {
            if (string.IsNullOrWhiteSpace(orgId)) return (null, null, null, null, ChooseFirst);
            var org = orgs?.FirstOrDefault(o => o.Id == orgId.Trim());
            bool hasContacts = org != null && contacts != null && contacts.Any(c => c.OrgId == org.Id);
            bool noContact = string.IsNullOrWhiteSpace(contactId);
            if (org != null && noContact && !hasContacts && capped)
                return (null, null, null, null, "DeepCarve has more contacts than the add-on reads, so it cannot tell whether " + org.Name + " has one. Make this quote on the DeepCarve site. Nothing was sent.");
            var contact = noContact || org == null ? null : contacts?.FirstOrDefault(c => c.Id == contactId.Trim() && c.OrgId == org.Id);
            var (name, email, no) = Client(org, contact, hasContacts || !noContact);
            if (no != null) return (null, null, null, null, no);
            return (org, contact, name, email, null);
        }

        /// <summary>Drops the lists from memory (after the window's lists are sent to the page, and after the quote is made or refused).</summary>
        internal static void Forget() { _orgs = null; _contacts = null; _shop = null; }
    }
}
