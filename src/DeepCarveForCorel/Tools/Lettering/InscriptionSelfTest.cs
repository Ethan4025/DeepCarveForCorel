using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.Connection;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The self-test of the inscription import (Connection\OrderInscription.cs, InscriptionPlace.Blocks / Ordered / Columns):
    /// canned answers shaped like the order layout file of 2026-12-07 (GET /v1/order/{order_number}), every name, date and
    /// epitaph made up. No network call, no CorelDRAW, nothing written. Run by tools\check-build.ps1.
    /// </summary>
    internal static class InscriptionSelfTest
    {
        // the layout's fields, made-up values; decedent_info repeats the decedents as the site does
        private const string Couple = @"{
  ""success"": true,
  ""data"": {
    ""id"": 41, ""order_number"": ""9999-26-0042"", ""order_status"": ""Confirmed"",
    ""family_name"": ""Quillfeather"", ""first_name"": ""Marigold"", ""last_name"": ""Brambleworth"",
    ""design"": null,
    ""decedents"": [
      { ""id"": 1, ""fk_order_id"": ""9999-26-0042"", ""first_name"": ""Alder"", ""middle_name"": ""J"", ""last_name"": ""Quillfeather"",
        ""maiden_name"": null, ""date_of_birth"": ""1931-02-03"", ""date_of_death"": ""2019-11-21"", ""names_date_format"": ""Month D, YYYY"",
        ""name_placement"": ""right"", ""is_active"": true, ""notes"": [] },
      { ""id"": 2, ""fk_order_id"": ""9999-26-0042"", ""first_name"": ""Wren"", ""middle_name"": ""Opal"", ""last_name"": ""Quillfeather"",
        ""maiden_name"": ""Thistle"", ""date_of_birth"": ""1934-07-09"", ""date_of_death"": null, ""names_date_format"": ""Month D, YYYY"",
        ""name_placement"": null, ""is_active"": true,
        ""notes"": [ { ""id"": 7, ""note_text"": ""carve later"", ""is_inscription_level"": false } ] },
      { ""id"": 3, ""first_name"": ""Removed"", ""last_name"": ""Person"", ""date_of_birth"": ""1900-01-01"", ""is_active"": false }
    ],
    ""epitaphs"": [ { ""id"": 5, ""epitaph"": ""Together\r\n  forever   in the meadow"", ""placement"": null, ""is_active"": true, ""notes"": [] } ],
    ""weddings"": [ { ""id"": 6, ""name1"": ""Alder"", ""name2"": ""Wren"", ""wedding_date"": ""1955-06-18"", ""wedding_date_format"": null, ""is_active"": true } ],
    ""inscription_notes"": [],
    ""lineItemList"": [],
    ""decedent_info"": { ""names_date_format"": ""Month D, YYYY"", ""wedding_date_format"": null, ""decedents"": [], ""epitaphs"": [], ""weddings"": [], ""inscription_note"": null }
  },
  ""message"": ""Order fetched successfully""
}";

        // the beta layout's own case: the order's lists empty, decedent_info holding the decedents; numeric format
        private const string FromInfo = @"{
  ""success"": true,
  ""data"": {
    ""order_number"": ""9999-26-0043"", ""family_name"": ""Pebbleton"",
    ""decedents"": [], ""epitaphs"": [], ""weddings"": [], ""inscription_notes"": [],
    ""decedent_info"": { ""names_date_format"": ""MM/DD/YYYY"", ""wedding_date_format"": null,
      ""decedents"": [ { ""first_name"": ""Fern"", ""middle_name"": null, ""last_name"": ""Marsh"", ""date_of_birth"": ""1950-12-01"",
                        ""date_of_death"": ""2024-03-05T00:00:00.000Z"", ""names_date_format"": null, ""is_active"": true } ],
      ""epitaphs"": [], ""weddings"": [], ""inscription_note"": null }
  },
  ""message"": ""ok""
}";

        // each epitaph placement the order form offers (Bottom, Top, none, Left, the shop's own words); year-only names
        // dates and a "Mon. DD, YYYY" wedding date (section 10's choices); all made up
        private const string Placements = @"{
  ""success"": true,
  ""data"": {
    ""order_number"": ""9999-26-0046"", ""family_name"": ""Hollowmere"",
    ""decedents"": [ { ""first_name"": ""Ivy"", ""last_name"": ""Hollowmere"", ""date_of_birth"": ""1940-04-07"", ""date_of_death"": ""2021-09-30"",
                     ""names_date_format"": null, ""name_placement"": ""Front"", ""is_active"": true } ],
    ""epitaphs"": [
      { ""id"": 1, ""epitaph"": ""At peace"", ""placement"": ""Bottom"", ""is_active"": true },
      { ""id"": 2, ""epitaph"": ""Rest in the hills"", ""placement"": ""Top"", ""is_active"": true },
      { ""id"": 3, ""epitaph"": ""Ever loved"", ""placement"": null, ""is_active"": true },
      { ""id"": 4, ""epitaph"": ""Gone fishing"", ""placement"": ""Left"", ""is_active"": true },
      { ""id"": 5, ""epitaph"": ""Beside the creek"", ""placement"": ""By the vase"", ""is_active"": true },
      { ""id"": 6, ""epitaph"": ""Removed words"", ""placement"": ""Top"", ""is_active"": false }
    ],
    ""weddings"": [ { ""wedding_date"": ""1962-06-18"", ""is_active"": true } ],
    ""inscription_notes"": [],
    ""decedent_info"": { ""names_date_format"": ""YYYY (year only)"", ""wedding_date_format"": ""Mon. DD, YYYY"",
      ""decedents"": [], ""epitaphs"": [], ""weddings"": [], ""inscription_note"": null }
  },
  ""message"": ""ok""
}";

        private static bool Near(double a, double b) => System.Math.Abs(a - b) < 1e-9;

        private const string NoInscription =@"{ ""success"": true, ""data"": { ""order_number"": ""9999-26-0044"", ""family_name"": ""Nobody"",
  ""decedents"": [], ""epitaphs"": [], ""weddings"": [], ""inscription_notes"": [],
  ""decedent_info"": { ""names_date_format"": null, ""wedding_date_format"": null, ""decedents"": [], ""epitaphs"": [], ""weddings"": [] } }, ""message"": ""ok"" }";

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }

            // dates in each of the order form's formats (docs\QuoteIntegration-2026-12-07.md section 10); English month names
            var unknown = new List<string>();
            var noteWas = OrderInscription.NoteUnknownFormat;
            OrderInscription.NoteUnknownFormat = f => unknown.Add(f);           // nothing written to the add-on log
            try
            {
                OrderInscription.ForgetUnknownFormats();
                Check(OrderInscription.FormatDate("1931-02-03", "Month D, YYYY") == "February 3, 1931", "Month D, YYYY: no leading zero");
                Check(OrderInscription.FormatDate("2019-11-21", "Month D, YYYY") == "November 21, 2019", "Month D, YYYY: two-digit day");
                Check(OrderInscription.FormatDate("1931-02-03", "Mon. DD, YYYY") == "Feb. 03, 1931", "Mon. DD, YYYY: leading zero");
                Check(OrderInscription.FormatDate("1955-12-25", "Mon. DD, YYYY") == "Dec. 25, 1955", "Mon. DD, YYYY: December");
                // short September is Sept. (owner, 2026-12-09); August and October unchanged
                Check(OrderInscription.FormatDate("1931-09-03", "Mon. DD, YYYY") == "Sept. 03, 1931" && OrderInscription.FormatDate("1931-08-03", "Mon. DD, YYYY") == "Aug. 03, 1931"
                      && OrderInscription.FormatDate("1931-10-03", "Mon. DD, YYYY") == "Oct. 03, 1931", "Mon. DD, YYYY: September is Sept.");
                Check(OrderInscription.FormatDate("1931-09-03", "Month D, YYYY") == "September 3, 1931" && OrderInscription.FormatDate("1931-09-03", "MM/DD/YYYY") == "09/03/1931",
                      "September in the other formats");
                Check(OrderInscription.FormatDate("2024-02-29", "Mon. DD, YYYY") == "Feb. 29, 2024" && OrderInscription.FormatDate("2023-02-29", "Mon. DD, YYYY") == "2023-02-29",
                      "leap day kept only in a leap year");
                // what Place inscription writes, Format dates reads back as the same date (it formats that lettering too, owner, 2026-12-09)
                for (int mo = 1; mo <= 12; mo++)
                {
                    var placed = OrderInscription.FormatDate("1931-" + mo.ToString("00") + "-03", "Mon. DD, YYYY");
                    var back = DateText.FindAll(placed, DateText.Default, 26);
                    Check(back.Count == 1 && back[0].Month == mo && back[0].Day == 3 && back[0].Year == 1931 && back[0].Length == placed.Length,
                          "Place inscription's " + placed + " is read by Format dates");
                }
                Check(OrderInscription.FormatDate("1931-02-03", "MM/DD/YYYY") == "02/03/1931", "MM/DD/YYYY");
                Check(OrderInscription.FormatDate("1931-10-13", "MM/DD/YYYY") == "10/13/1931", "MM/DD/YYYY: two digits");
                Check(OrderInscription.FormatDate("1931-02-03", "YYYY (year only)") == "1931", "YYYY (year only)");
                Check(OrderInscription.FormatDate("1931-02-03", "YYYY") == "1931", "YYYY alone: year only");
                Check(OrderInscription.FormatDate("1931-02-03", "  mon.  dd,  yyyy ") == "Feb. 03, 1931", "case and spaces do not matter");
                Check(OrderInscription.DatesLine("1931-02-03", "2019-11-21", "YYYY (year only)") == "1931 - 2019", "year only dates line");
                Check(OrderInscription.DatesLine("1931-02-03", null, "MM/DD/YYYY") == "02/03/1931 -", "living, numeric");
                Check(OrderInscription.FormatDate("1931-02-03", null) == "February 3, 1931" && OrderInscription.FormatDate("1931-02-03", " ") == "February 3, 1931",
                      "no format: Month D, YYYY");
                Check(unknown.Count == 0, "known formats are not noted (" + string.Join(", ", unknown) + ")");
                Check(OrderInscription.FormatDate("1931-02-03", "D Month YYYY") == "February 3, 1931", "unknown format: Month D, YYYY");
                Check(OrderInscription.FormatDate("1931-02-03", "MMMM Do, YYYY") == "February 3, 1931", "unknown pattern: Month D, YYYY");
                Check(OrderInscription.FormatDate("1955-06-18", "d month yyyy") == "June 18, 1955" && OrderInscription.FormatDate("1931-02-03", "D MONTH YYYY") == "February 3, 1931",
                      "unknown format again: Month D, YYYY");
                Check(unknown.Count == 2 && unknown[0] == "D Month YYYY" && unknown[1] == "MMMM Do, YYYY",
                      "unknown formats noted once each (" + string.Join(" | ", unknown) + ")");
            }
            finally { OrderInscription.NoteUnknownFormat = noteWas; OrderInscription.ForgetUnknownFormats(); }   // a real order's format is still logged
            Check(OrderInscription.FormatDate("2024-03-05T00:00:00.000Z", "MM/DD/YYYY") == "03/05/2024", "a date with a time");
            Check(OrderInscription.FormatDate("sometime in 1931", "MM/DD/YYYY") == "sometime in 1931", "an unreadable date is kept");
            Check(OrderInscription.FormatDate("1931-02-30", "MM/DD/YYYY") == "1931-02-30", "an impossible date is kept");
            Check(OrderInscription.FormatDate(null, "MM/DD/YYYY") == null && OrderInscription.FormatDate("  ", null) == null, "no date");
            Check(OrderInscription.DatesLine("1931-02-03", null, null) == "February 3, 1931 -", "living: birth date and a dash");
            Check(OrderInscription.DatesLine(null, null, null) == null, "no dates line");

            // a couple, a wedding and an epitaph
            var read = OrderInscription.FromAnswer("9999-26-0042", Couple);
            var plan = read.Plan;
            Check(read.Error == null && plan != null, "couple: read");
            if (plan != null)
            {
                Check(plan.FamilyName == "Quillfeather", "couple: family name");
                Check(plan.HasInscription, "couple: has an inscription");
                Check(plan.People.Count == 2, "couple: inactive person left out (" + plan.People.Count + ")");
                Check(plan.People.Count > 0 && plan.People[0].Name == "Alder J." && plan.People[0].Dates == "February 3, 1931 - November 21, 2019",
                      "couple: first person (" + (plan.People.Count > 0 ? plan.People[0].Name + " / " + plan.People[0].Dates : "") + ")");
                Check(plan.People.Count > 1 && plan.People[1].Name == "Wren Opal (Thistle)" && plan.People[1].Dates == "July 9, 1934 -",
                      "couple: second person, living, maiden name");
                Check(plan.People.Count > 0 && plan.People[0].Placement == "right", "couple: placement");
                Check(plan.Weddings.Count == 1 && plan.Weddings[0] == "Married June 18, 1955", "couple: wedding line");
                Check(plan.Epitaphs.Count == 1 && plan.Epitaphs[0] == "Together\nforever in the meadow", "couple: epitaph lines kept, tidied");
                Check(plan.DateFormat == "Month D, YYYY", "couple: date format");
                Check(plan.People.All(p => LetteringRoles.IsDate(p.Dates)), "couple: dates lines read as dates by the lettering tools");
                Check(LetteringRoles.IsDate(plan.Weddings[0]), "couple: wedding line reads as a date");
                Check(!LetteringRoles.IsDate(plan.People[0].Name), "couple: a name is not a date");

                var sum = plan.ToSummary();
                Check(sum.Names.Count == 2 && sum.Dates.Count == 2 && sum.Other == "Married June 18, 1955\nTogether\nforever in the meadow", "couple: summary");

                // each person's three texts (owner Q16): first name, last name (even when it is the family name), date 1 over date 2
                Check(plan.People.Count > 1 && plan.People[0].First == "Alder J." && plan.People[0].Last == "Quillfeather"
                      && plan.People[0].Date1 == "February 3, 1931" && plan.People[0].Date2 == "November 21, 2019", "couple: first person's three texts");
                Check(plan.People.Count > 1 && plan.People[1].First == "Wren Opal (Thistle)" && plan.People[1].Last == "Quillfeather"
                      && plan.People[1].Date1 == "July 9, 1934" && plan.People[1].Date2 == null, "couple: second person's texts, living");
                Check(plan.People.All(p => LetteringRoles.IsDate(p.Date1)), "couple: date 1 reads as a date");

                // the texts: family name; a row of first names, of last names, of dates (left placement first); the wedding line; the epitaph
                var blocks = InscriptionPlace.Blocks(plan);
                Check(blocks.Count == 9, "couple: nine texts (" + blocks.Count + ")");
                if (blocks.Count == 9)
                {
                    Check(blocks[0].Role == LetterRole.FamilyName && blocks[0].Row == 0 && blocks[0].Person == -1, "couple: family name first");
                    Check(blocks[1].Lines.SequenceEqual(new[] { "Wren Opal (Thistle)" }) && blocks[2].Lines.SequenceEqual(new[] { "Alder J." }),
                          "couple: first names, right placement goes right");
                    Check(blocks[1].Person == 0 && blocks[2].Person == 1 && blocks[3].Person == 0 && blocks[4].Person == 1 && blocks[5].Person == 0 && blocks[6].Person == 1,
                          "couple: each person keeps one column");
                    Check(blocks[1].Row == 1 && blocks[2].Row == 1 && blocks[3].Row == 2 && blocks[4].Row == 2 && blocks[5].Row == 3 && blocks[6].Row == 3,
                          "couple: first names, last names, dates on three rows");
                    Check(blocks[3].Lines.SequenceEqual(new[] { "Quillfeather" }) && blocks[4].Lines.SequenceEqual(new[] { "Quillfeather" }), "couple: last names");
                    Check(blocks[1].Roles.SequenceEqual(new[] { LetterRole.Names }) && blocks[3].Roles.SequenceEqual(new[] { LetterRole.Names }), "couple: names roles");
                    Check(blocks[5].Lines.SequenceEqual(new[] { "July 9, 1934" }) && blocks[5].Role == LetterRole.Dates, "couple: living, date 1 alone");
                    Check(blocks[6].Lines.SequenceEqual(new[] { "February 3, 1931", "November 21, 2019" })
                          && blocks[6].Roles.SequenceEqual(new[] { LetterRole.Dates, LetterRole.Dates }), "couple: date 1 over date 2, one text");
                    Check(blocks[7].Roles.SequenceEqual(new[] { LetterRole.Dates }) && blocks[7].Row == 4 && blocks[7].Person == -1, "couple: wedding line is dates");
                    Check(blocks[8].Role == LetterRole.Epitaph && blocks[8].Lines.Count == 2 && blocks[8].Row == 5, "couple: epitaph two lines last");
                    // Format dates formats Place inscription's dates too (owner, 2026-12-09, answer 5 "No"): every text with a date
                    // line is marked names or dates, which Format dates takes even with several texts selected
                    Check(blocks.Where(b => b.Roles.Contains(LetterRole.Dates)).All(b => LetteringRoleTools.FormatDatesTakes(b.Role, false)),
                          "couple: Format dates takes every placed text with a date");
                    Check(!LetteringRoleTools.FormatDatesTakes(blocks[0].Role, false) && !LetteringRoleTools.FormatDatesTakes(blocks[8].Role, false),
                          "couple: Format dates leaves the family name and epitaph alone");
                }
            }

            // the people from decedent_info, numeric format, no wedding format
            var info = OrderInscription.FromAnswer("9999-26-0043", FromInfo).Plan;
            Check(info != null && info.People.Count == 1 && info.People[0].Name == "Fern Marsh" && info.People[0].Dates == "12/01/1950 - 03/05/2024",
                  "decedent_info: person (" + (info != null && info.People.Count > 0 ? info.People[0].Name + " / " + info.People[0].Dates : "") + ")");
            Check(info != null && info.People.Count == 1 && info.People[0].First == "Fern" && info.People[0].Last == "Marsh"
                  && info.People[0].Date1 == "12/01/1950" && info.People[0].Date2 == "03/05/2024", "decedent_info: three texts");

            // epitaph placement: Top above the names, Bottom at the bottom, anything else below the names
            var placedPlan = OrderInscription.FromAnswer("9999-26-0046", Placements).Plan;
            Check(placedPlan != null && placedPlan.Epitaphs.Count == 5 && placedPlan.EpitaphPlacements.Count == 5, "placements: five epitaphs read");
            if (placedPlan != null && placedPlan.EpitaphPlacements.Count == 5)
            {
                Check(placedPlan.EpitaphPlacements.SequenceEqual(new[] { "bottom", "top", null, "left", "by the vase" }),
                      "placements: as the order gives them, lower case (" + string.Join(", ", placedPlan.EpitaphPlacements) + ")");
                Check(placedPlan.DateFormat == "YYYY (year only)" && placedPlan.People.Count == 1 && placedPlan.People[0].Dates == "1940 - 2021",
                      "placements: year only dates");
                Check(placedPlan.Weddings.Count == 1 && placedPlan.Weddings[0] == "Married Jun. 18, 1962", "placements: wedding in Mon. DD, YYYY");
                var pb = InscriptionPlace.Blocks(placedPlan);
                var order = string.Join(" / ", pb.Select(b => b.Lines[0]));
                Check(order == "Hollowmere / Rest in the hills / Ivy / Hollowmere / 1940 / Married Jun. 18, 1962 / Ever loved / Gone fishing / Beside the creek / At peace",
                      "placements: layout order (" + order + ")");
                Check(pb.Select(b => b.Row).SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }), "placements: one row each, top to bottom");
                Check(pb.Select(b => b.AtBottom).SequenceEqual(new[] { false, false, false, false, false, false, false, false, false, true }), "placements: only Bottom at the bottom");
                Check(pb[1].Role == LetterRole.Epitaph && pb[9].Role == LetterRole.Epitaph, "placements: epitaph role");
                Check(pb[4].Lines.SequenceEqual(new[] { "1940", "2021" }), "placements: year only, date 1 over date 2");
            }
            Check(InscriptionPlace.SpotOf("Top") == InscriptionPlace.EpitaphSpot.Above && InscriptionPlace.SpotOf(" BOTTOM ") == InscriptionPlace.EpitaphSpot.Bottom
                  && InscriptionPlace.SpotOf(null) == InscriptionPlace.EpitaphSpot.Below && InscriptionPlace.SpotOf("Right") == InscriptionPlace.EpitaphSpot.Below
                  && InscriptionPlace.SpotOf("Other...") == InscriptionPlace.EpitaphSpot.Below, "placements: spot of each word");
            // the same plan without placements keeps the old order (people, wedding, epitaphs last)
            var plain = new InscriptionPlan { FamilyName = "Hollowmere" };
            plain.People.Add(new InscriptionPerson { Name = "Ivy", Dates = "1940 -" });
            plain.Epitaphs.Add("Ever loved");                                   // no placement entry at all: below the names
            var plainBlocks = InscriptionPlace.Blocks(plain);
            Check(plainBlocks.Count == 4 && plainBlocks[3].Lines[0] == "Ever loved" && plainBlocks[3].Row == 3 && !plainBlocks[3].AtBottom,
                  "placements: missing placement goes below the names");
            // a person with only the name and dates lines (no separate parts): the name as the first text, the dates as the dates text
            Check(plainBlocks.Count == 4 && plainBlocks[1].Lines.SequenceEqual(new[] { "Ivy" }) && plainBlocks[1].Row == 1
                  && plainBlocks[2].Lines.SequenceEqual(new[] { "1940 -" }) && plainBlocks[2].Row == 2 && plainBlocks[2].Role == LetterRole.Dates,
                  "person without parts: name and dates texts");
            // no date of birth: the date of death alone; nothing at all: no texts
            var parts = InscriptionPlace.TextsOf(new InscriptionPerson { First = "Rowan", Date2 = "2001" });
            Check(parts[0].SequenceEqual(new[] { "Rowan" }) && parts[1] == null && parts[2].SequenceEqual(new[] { "2001" }), "no date of birth: date of death alone");
            var empty = new InscriptionPlan();
            empty.People.Add(new InscriptionPerson { Name = " " });
            Check(InscriptionPlace.Blocks(empty).Count == 0, "a person with nothing: no texts");

            // "Place inscription again?": only "Place another copy" places; Leave it, Cancel or closing place nothing
            Check(InscriptionPlace.PlaceAgain(1) && !InscriptionPlace.PlaceAgain(0) && !InscriptionPlace.PlaceAgain(-1), "place again: only Place another copy places");
            var scriptedWas = ToolDialogs.Scripted;
            try
            {
                ToolDialogs.Scripted = (kind, title, message) => null;          // nothing scripted: the safe answer
                Check(!InscriptionPlace.PlaceAgain(ToolDialogs.Choose("Place inscription again?", "test", "Leave it", "Place another copy")),
                      "place again: an unanswered question places nothing");
            }
            finally { ToolDialogs.Scripted = scriptedWas; }

            // the rows' tops: stacked and centered; a Bottom row held at the bottom; too little room stacks everything
            var t1 = InscriptionPlace.RowTops(0, 20, new[] { 2.0, 3.0 }, new[] { false, false }, 1, 1);
            Check(Near(t1[0], 13) && Near(t1[1], 10), "row tops: centered stack (" + t1[0] + ", " + t1[1] + ")");
            var t2 = InscriptionPlace.RowTops(0, 20, new[] { 2.0, 3.0, 1.0 }, new[] { false, false, true }, 1, 1);
            Check(Near(t2[2], 2) && Near(t2[0], 14.5) && Near(t2[1], 11.5), "row tops: bottom row at the bottom (" + string.Join(", ", t2) + ")");
            var t3 = InscriptionPlace.RowTops(0, 8, new[] { 2.0, 3.0, 1.0 }, new[] { false, false, true }, 1, 1);
            Check(Near(t3[0], 8) && Near(t3[1], 5) && Near(t3[2], 1), "row tops: no room, one stack (" + string.Join(", ", t3) + ")");
            var t4 = InscriptionPlace.RowTops(10, 20, new[] { 1.0 }, new[] { true }, 1, 1);
            Check(Near(t4[0], 12), "row tops: only a bottom row (" + t4[0] + ")");

            // no inscription; refusals
            var none = OrderInscription.FromAnswer("9999-26-0044", NoInscription).Plan;
            Check(none != null && !none.HasInscription && none.FamilyName == "Nobody", "no inscription: a family name alone is not one");
            Check(OrderInscription.FromAnswer("9999-26-0045", @"{ ""success"": false, ""message"": ""Order not found"" }").Error != null, "success false refused");
            Check(OrderInscription.FromAnswer("9999-26-0045", "<html>maintenance</html>").Error != null, "not JSON refused");
            Check(OrderInscription.FromAnswer("9999-26-0045", @"{ ""success"": true, ""data"": null }").Error != null, "no data refused");
            var signedOut = OrderInscription.ReadAsync(null, "9999-26-0042").GetAwaiter().GetResult();
            Check(signedOut.Plan == null && signedOut.Error != null && signedOut.Error.StartsWith("Sign in"), "signed out refused");
            var noOrder = OrderInscription.ReadAsync(null, " ").GetAwaiter().GetResult();
            Check(noOrder.Plan == null && noOrder.Error == "Open an order first.", "no order refused");

            // columns: equal columns when the texts fit, else packed and centered
            var eq = InscriptionPlace.Columns(0, 40, new[] { 10.0, 12.0 }, 3);
            Check(eq[0] == 10 && eq[1] == 30, "columns: equal");
            var packed = InscriptionPlace.Columns(0, 20, new[] { 10.0, 12.0 }, 2);
            Check(System.Math.Abs(packed[0] - 3) < 1e-9 && System.Math.Abs(packed[1] - 16) < 1e-9, "columns: packed (" + packed[0] + ", " + packed[1] + ")");
            return fails;
        }
    }
}
