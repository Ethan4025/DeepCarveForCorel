using System;
using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The quote's customer (round 7, batch cp; SbCustomers), checked with canned answers in the shapes read on beta
    /// (docs\QuoteIntegration-2026-12-07.md section 16). Made-up names, ids and example.com e-mails only. Run from
    /// SbQuoteSelfTest (tools\check-build.ps1). Reads no settings, writes no file, and never calls DeepCarve.
    /// </summary>
    internal static class SbCustomersSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add("quote customer: " + what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add("quote customer: " + what + ": " + ex.GetType().Name + " " + ex.Message); } }

            var orgsAnswer = JObject.Parse(@"{ message: 'ok', data: [
                { organization_id: 41, organization_name: 'Zeta Funeral Home', email_id: 'office@zeta.example.com', city: 'Elberton', state: 'GA', is_active: true, parent_org_id: 2 },
                { organization_id: 42, organization_name: '  Alpha   Memorials ', email_id: null, city: 'Athens', state: null, is_active: 1 },
                { organization_id: 43, organization_name: 'Closed Chapel', email_id: 'x@closed.example.com', is_active: false },
                { organization_id: 44, organization_name: 'Old Retailer', is_active: '0' },
                { organization_id: 45, organization_name: 'No Flag Retailer' },
                { organization_id: null, organization_name: 'No Id', is_active: true },
                { organization_id: 46, organization_name: '', is_active: true },
                { organization_id: 47, organization_name: 'Beta Retail', email_id: '', is_active: 'true' } ] }");
            var page1 = JObject.Parse(@"{ page: 1, limit: 50, count: 4, data: [
                { organization_id: 41, organization_name: 'Zeta Funeral Home', org_user_id: 901, fname: 'Pat', lname: 'Doe', email: 'pat@zeta.example.com', is_external: true, role_id: 7, role_name: 'Funeral Director' },
                { organization_id: 42, organization_name: 'Alpha Memorials', org_user_id: 902, fname: 'Lee', lname: null, email: null, role_name: 'Retailer' },
                { organization_id: 47, organization_name: 'Beta Retail', org_user_id: 903, fname: 'Kim', lname: 'Roe', email: '' },
                { organization_id: 43, organization_name: 'Closed Chapel', org_user_id: 904, fname: 'Al', lname: 'Coe', email: 'al@closed.example.com' },
                { org_user_id: 905, fname: 'No', lname: 'Org' } ] }");

            Try("organizations", () =>
            {
                var orgs = SbCustomers.Orgs(orgsAnswer);
                Check(orgs != null && orgs.Count == 3, "only active organizations with an id and a name (3), got " + (orgs?.Count ?? -1));
                Check(orgs != null && orgs.Select(o => o.Name).SequenceEqual(new[] { "Alpha Memorials", "Beta Retail", "Zeta Funeral Home" }), "sorted by name, spaces tidied");
                var z = orgs?.FirstOrDefault(o => o.Id == "41");
                Check(z != null && z.Place == "Elberton, GA" && z.Email == "office@zeta.example.com", "place and e-mail read");
                Check(orgs?.FirstOrDefault(o => o.Id == "42")?.Place == "Athens" && orgs?.FirstOrDefault(o => o.Id == "47")?.Email == null, "a place without a state; an empty e-mail is none");
                Check(SbCustomers.Orgs(JObject.Parse("{ message: 'x' }")) == null, "an answer with no list is unreadable (null), not empty");
                Check(SbCustomers.Orgs(JObject.Parse("{ data: [] }")).Count == 0, "an empty list is empty");
                Check(SbCustomers.Active(new JValue("Active")) && SbCustomers.Active(new JValue("1")) && !SbCustomers.Active(new JValue("no")) && !SbCustomers.Active(null), "is_active words");
            });

            Try("contacts, paged 50", () =>
            {
                var list = SbCustomers.ContactsPage(page1, out int rows, out int? count);
                Check(rows == 5 && count == 4, "rows on the page and the answer's count");
                Check(list != null && list.Count == 4 && list.All(c => c.OrgId != null), "a contact with no organization is left out");
                var lee = list?.FirstOrDefault(c => c.Id == "902");
                Check(lee != null && lee.Name == "Lee" && lee.Email == null && lee.Role == "Retailer", "a contact with no last name or e-mail");
                Check(SbCustomers.ContactsPage(JObject.Parse("{ count: 0 }"), out _, out _) == null, "an answer with no list is unreadable");
                Check(SbCustomers.MorePages(1, 50, 50, 120) && !SbCustomers.MorePages(3, 20, 120, 120), "a full page reads the next; a short page is the last");
                Check(!SbCustomers.MorePages(2, 50, 100, 100), "the count reached: no more pages");
                Check(SbCustomers.MorePages(1, 50, 50, 50) && SbCustomers.MorePages(2, 50, 100, 50), "a count no larger than a full page may be the page's own rows: the next page is read");
                Check(SbCustomers.MorePages(1, 50, 50, null) && !SbCustomers.MorePages(SbCustomers.MaxPages, 50, 2000, null), "no count: until a short page, at most " + SbCustomers.MaxPages + " pages");
                var into = new List<SbCustomers.Contact>();
                Check(SbCustomers.AddNew(into, list) == 4 && SbCustomers.AddNew(into, list) == 0 && into.Count == 4, "a page that repeats adds no contact twice");
            });

            Try("the quote's client", () =>
            {
                var orgs = SbCustomers.Orgs(orgsAnswer);
                var contacts = SbCustomers.ContactsPage(page1, out _, out _);
                SbCustomers.Org O(string id) => orgs.First(o => o.Id == id);
                SbCustomers.Contact P(string id) => contacts.First(c => c.Id == id);
                var a = SbCustomers.Client(O("41"), P("901"));
                Check(a.Refusal == null && a.Name == "Pat Doe" && a.Email == "pat@zeta.example.com", "the contact's name and e-mail");
                var b = SbCustomers.Client(O("42"), P("902"));
                Check(b.Refusal != null && b.Refusal.Contains("no e-mail") && b.Refusal.Contains("Alpha Memorials") && b.Email == null, "no e-mail for the contact or the organization: refused plainly");
                var orgMail = new SbCustomers.Org { Id = "47", Name = "Beta Retail", Email = "desk@beta.example.com" };
                var c = SbCustomers.Client(orgMail, P("903"));
                Check(c.Refusal == null && c.Email == "desk@beta.example.com" && c.Name == "Kim Roe", "no contact e-mail: the organization's");
                Check(SbCustomers.Client(O("41"), P("902")).Refusal != null, "a contact of another organization is refused");
                Check(SbCustomers.Client(null, P("901")).Refusal != null && SbCustomers.Client(O("41"), null).Refusal != null, "no organization or no contact: refused");

                var body = new JObject { ["fk_organization_id"] = null, ["fk_client_org_user_id"] = null, ["reference_name"] = "Bevel (Shape Builder a1b2c3d4)", ["client_name"] = null, ["client_email"] = null };
                SbCustomers.Fill(body, O("41"), P("901"), a.Name, a.Email);
                Check(body["fk_organization_id"].Type == JTokenType.Integer && (long)body["fk_organization_id"] == 41, "fk_organization_id is the organization's id, as a number");
                Check((long)body["fk_client_org_user_id"] == 901 && (string)body["client_name"] == "Pat Doe" && (string)body["client_email"] == "pat@zeta.example.com", "contact id, name and e-mail on the body");
                Check(!body.ToString().Contains("Customer to be chosen"), "no placeholder client any more");
            });

            // round 8, batch nc (owner answer 3): a funeral home with no contact in DeepCarve is usable with its own name and e-mail
            Try("a funeral home with no contact", () =>
            {
                var orgs = SbCustomers.Orgs(orgsAnswer);
                orgs.Add(new SbCustomers.Org { Id = "48", Name = "Lone Funeral Home", Place = "Elberton, GA", Email = "desk@lone.example.com" });
                orgs.Add(new SbCustomers.Org { Id = "49", Name = "Quiet Chapel", Email = null });
                var contacts = SbCustomers.ContactsPage(page1, out _, out _);
                var lone = SbCustomers.Resolve(orgs, contacts, false, "48", null);
                Check(lone.Refusal == null && lone.Org?.Id == "48" && lone.Contact == null, "no contact: the funeral home itself, got " + (lone.Refusal ?? "ok"));
                Check(lone.Name == "Lone Funeral Home" && lone.Email == "desk@lone.example.com", "its own name and e-mail on the quote");
                Check(SbCustomers.Resolve(orgs, contacts, false, "48", "  ").Refusal == null, "a blank contact id is no contact");
                var quiet = SbCustomers.Resolve(orgs, contacts, false, "49", null);
                Check(quiet.Refusal != null && quiet.Refusal.Contains("no contact and no e-mail") && quiet.Refusal.Contains("Quiet Chapel") && quiet.Email == null, "no contact and no e-mail: refused plainly");
                var zeta = SbCustomers.Resolve(orgs, contacts, false, "41", null);
                Check(zeta.Refusal != null && zeta.Refusal.Contains("Choose a contact at Zeta Funeral Home") && zeta.Org == null, "a funeral home WITH contacts still needs one");
                Check(SbCustomers.Resolve(orgs, contacts, false, "41", "901").Refusal == null, "a funeral home with contacts and its contact: as before");
                Check(SbCustomers.Resolve(orgs, contacts, false, "48", "901").Refusal != null, "another organization's contact is refused");
                Check(SbCustomers.Resolve(orgs, contacts, true, "48", null).Refusal?.Contains("more contacts than the add-on reads") == true, "the contact list stopped at its limit: no contact is refused");
                Check(SbCustomers.Resolve(orgs, contacts, false, null, null).Refusal == SbCustomers.ChooseFirst && SbCustomers.Resolve(orgs, contacts, false, "99", null).Refusal != null, "no organization, or one not in the list: refused");
                Check(SbCustomers.Client(orgs.First(o => o.Id == "48"), null).Refusal != null, "Client without the no-contact flag still wants a contact");

                var body = new JObject { ["fk_organization_id"] = null, ["fk_client_org_user_id"] = null, ["reference_name"] = "Bevel (Shape Builder a1b2c3d4)", ["client_name"] = null, ["client_email"] = null };
                SbCustomers.Fill(body, lone.Org, null, lone.Name, lone.Email);
                Check((long)body["fk_organization_id"] == 48, "fk_organization_id is the funeral home's id");
                Check(body.Property("fk_client_org_user_id") != null && body["fk_client_org_user_id"].Type == JTokenType.Null, "fk_client_org_user_id stays in the body as null");
                Check((string)body["client_name"] == "Lone Funeral Home" && (string)body["client_email"] == "desk@lone.example.com", "client name and e-mail are the funeral home's");

                var all = SbCustomers.Remember(null, "|stone-e", "48", null);
                Check(all["|stone-e"]["contact"].Type == JTokenType.Null && SbCustomers.Picked(all, "|stone-e") == ("48", null), "remembered with contact null (ids only)");
                Check(!all.ToString().Contains("Lone") && !all.ToString().Contains("@"), "no name or e-mail is remembered");
                var page = SbCustomers.ForPage(orgs, contacts, ("48", null), false);
                Check(!page.ToString().Contains("@") && (bool)page["orgs"].First(o => (string)o["id"] == "48")["email"] && page["picked"]["contact"].Type == JTokenType.Null, "the page gets only whether the funeral home has an e-mail");
            });

            Try("what the page gets", () =>
            {
                var orgs = SbCustomers.Orgs(orgsAnswer);
                var contacts = SbCustomers.ContactsPage(page1, out _, out _);
                var page = SbCustomers.ForPage(orgs, contacts, ("41", "901"), false);
                var text = page.ToString();
                Check(!text.Contains("@"), "no e-mail address goes to the page");
                Check(((JArray)page["contacts"]).Count == 3, "only contacts of the active organizations (Closed Chapel's is left out)");
                Check((bool)page["orgs"][0]["email"] == false && (bool)page["orgs"][2]["email"] == true, "the page knows only whether there is an e-mail");
                Check((string)page["picked"]["org"] == "41" && (string)page["picked"]["contact"] == "901", "the remembered pick");
            });

            Try("remembered picks (ids only)", () =>
            {
                var all = SbCustomers.Remember(null, "|stone-a", "41", "901");
                all = SbCustomers.Remember(all, "|stone-b", "47", "903");
                Check(SbCustomers.Picked(all, "|stone-a") == ("41", "901"), "the stone's own pick first");
                Check(SbCustomers.Picked(all, "|stone-c") == ("47", "903"), "a stone with none: the last pick");
                Check(SbCustomers.Picked(null, "|stone-a") == (null, null), "nothing remembered: none");
                var text = all.ToString();
                Check(!text.Contains("@") && !text.Contains("Pat") && !text.Contains("Zeta"), "no name or e-mail is remembered");
                var before = all.ToString();
                SbCustomers.Remember(all, "|stone-d", "42", "902");
                Check(all.ToString() == before, "Remember does not change the object it was given");
            });

            return fails;
        }
    }
}
