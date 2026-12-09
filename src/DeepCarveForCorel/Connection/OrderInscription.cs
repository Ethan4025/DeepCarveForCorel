using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Models;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Connection
{
    /// <summary>One person of an inscription: the name line and the dates line (null when the order has no dates), used by
    /// the order list's Inscription box; and the three texts Place inscription makes (owner Q16, 2026-12-07, until the
    /// Library templates exist): <see cref="First"/>, <see cref="Last"/>, and <see cref="Date1"/> over <see cref="Date2"/>.</summary>
    internal sealed class InscriptionPerson
    {
        public string Name;
        public string Dates;
        /// <summary>The first name text: first, middle (one letter gets a period) and the maiden name in parentheses; null when none.</summary>
        public string First;
        /// <summary>The last name text (always, even when it is the family name); null when none.</summary>
        public string Last;
        /// <summary>The date of birth in the order's format; null when none.</summary>
        public string Date1;
        /// <summary>The date of death in the order's format; null for a living person.</summary>
        public string Date2;
        /// <summary>The order's name_placement, lower case; null when not given. DeepCarve's order form offers Front, Back,
        /// Base or the shop's own words (which side of the stone, not left or right); only "left" and "right" move a person.</summary>
        public string Placement;
    }

    /// <summary>
    /// One order's inscription as it goes on the stone: the family name, each person's name and dates, the wedding
    /// date lines and the epitaphs, already written out in the order's date format. Built by <see cref="OrderInscription"/>.
    /// </summary>
    internal sealed class InscriptionPlan
    {
        public string OrderId;
        public string FamilyName;
        public readonly List<InscriptionPerson> People = new List<InscriptionPerson>();
        public readonly List<string> Weddings = new List<string>();
        public readonly List<string> Epitaphs = new List<string>();
        /// <summary>Each epitaph's "placement" as the order gives it (Left, Right, Top, Bottom or the shop's own words),
        /// lower case, null when not given; one per entry of <see cref="Epitaphs"/>, in the same order.</summary>
        public readonly List<string> EpitaphPlacements = new List<string>();
        /// <summary>The names date format as the order gives it ("Month D, YYYY"), or null.</summary>
        public string DateFormat;

        /// <summary>A family name alone is not an inscription: it needs a person, a wedding date or an epitaph.</summary>
        public bool HasInscription => People.Count > 0 || Weddings.Count > 0 || Epitaphs.Count > 0;

        /// <summary>The order list's Inscription box (names, dates, the wedding lines and epitaphs as "other").</summary>
        public Inscription ToSummary()
        {
            var other = Weddings.Concat(Epitaphs).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
            return new Inscription
            {
                Names = People.Select(p => p.Name ?? "").ToList(),
                Dates = People.Select(p => p.Dates ?? "").ToList(),
                DateFormat = DateFormat,
                Other = other.Count == 0 ? null : string.Join("\n", other)
            };
        }
    }

    /// <summary>How reading one order's inscription went: the plan, or plain words saying why not.</summary>
    internal sealed class InscriptionRead
    {
        public InscriptionPlan Plan;
        public string Error;
        /// <summary>The order's "data" as DeepCarve gave it, for the "Changed in DeepCarve" check (Connection\OrderWatch.cs)
        /// right after the read; never logged, kept or written anywhere.</summary>
        internal JObject Detail;
        public static InscriptionRead Fail(string error) => new InscriptionRead { Error = error };
    }

    /// <summary>
    /// The inscription of one DeepCarve order (Place inscription, Orders docker). Reads GET /v1/order/{order_number} - a
    /// signed-in read-only GET, the one Check order layout used; read when a signed-in order is opened or followed in the
    /// docker and again when Place inscription is clicked - and turns its decedents, weddings, epitaphs
    /// and date formats (docs\OrderLayout_Probe.md, the layout file of 2026-12-07; docs\QuoteIntegration-2026-12-07.md
    /// section 10) into an <see cref="InscriptionPlan"/>. Nothing of the order is logged or written to disk; only counts
    /// are logged. Self-test: Tools\Lettering\InscriptionSelfTest.cs (canned answers with made-up names).
    /// </summary>
    internal static class OrderInscription
    {
        /// <summary>The site's own words for the only date format seen on DeepCarve; used when the order gives none.</summary>
        public const string DefaultFormat = "Month D, YYYY";

        private static readonly Regex OrderNumber = new Regex(@"^[A-Za-z0-9][A-Za-z0-9\-]{0,39}$", RegexOptions.CultureInvariant);

        /// <summary>Reads the order from DeepCarve and makes its plan. Never throws for a refusal or a network fault.</summary>
        public static async Task<InscriptionRead> ReadAsync(IDeepCarveClient client, string orderId, CancellationToken ct = default)
        {
            var number = (orderId ?? "").Trim();
            if (number.Length == 0) return InscriptionRead.Fail("Open an order first.");
            if (client == null || !client.IsConnected)
                return InscriptionRead.Fail("Sign in to DeepCarve first. The inscription comes from the order on DeepCarve (sample orders have none to place).");
            if (!OrderNumber.IsMatch(number)) return InscriptionRead.Fail("Order " + number + " is not a DeepCarve order number.");
            var bridge = client as SessionBridgeClient;
            if (bridge == null) return InscriptionRead.Fail("The inscription can only be read from DeepCarve in CorelDRAW.");

            ApiResult answer;
            try { answer = await bridge.GetOrderDetailAsync(number, ct).ConfigureAwait(false); }
            catch (NotSignedInException) { return InscriptionRead.Fail("Sign in to DeepCarve first. The sign-in has run out."); }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is OperationCanceledException)
            {
                return InscriptionRead.Fail("DeepCarve could not be reached. Check the internet connection and try again.");
            }
            var body = answer.Body;
            answer.Body = null;
            if (answer.Status == 404) return InscriptionRead.Fail("Order " + number + " was not found on DeepCarve.");
            if (!answer.Ok) return InscriptionRead.Fail("DeepCarve did not give order " + number + " (answer " + answer.Status + ").");
            var read = FromAnswer(number, body);
            if (read.Plan != null)
                Log.Write("inscription: order read, " + read.Plan.People.Count + " people, " + read.Plan.Weddings.Count + " weddings, " +
                          read.Plan.Epitaphs.Count + " epitaphs");
            return read;
        }

        /// <summary>The plan from DeepCarve's answer { success, data: { ... }, message }; Error when it is not an order.</summary>
        public static InscriptionRead FromAnswer(string orderId, string body)
        {
            var root = DeepCarveMapper.Parse(body) as JObject;
            if (root == null) return InscriptionRead.Fail("DeepCarve answered, but not with the order's details.");
            var success = root["success"];
            if (success != null && success.Type == JTokenType.Boolean && !(bool)success)
                return InscriptionRead.Fail("DeepCarve did not give order " + orderId + ".");
            var data = root["data"] as JObject;
            if (data == null) return InscriptionRead.Fail("DeepCarve answered, but not with the order's details.");
            return new InscriptionRead { Plan = FromOrder(orderId, data), Detail = data };
        }

        /// <summary>The plan from the order's "data" object.</summary>
        public static InscriptionPlan FromOrder(string orderId, JObject data)
        {
            var plan = new InscriptionPlan { OrderId = orderId };
            if (data == null) return plan;
            var info = data["decedent_info"] as JObject;

            plan.FamilyName = Clean(DeepCarveMapper.Str(data["family_name"]));
            var namesFormat = Clean(DeepCarveMapper.Str(info?["names_date_format"]));
            var weddingFormat = Clean(DeepCarveMapper.Str(info?["wedding_date_format"]));

            foreach (var d in Active(data["decedents"], info?["decedents"]))
            {
                var format = Clean(DeepCarveMapper.Str(d["names_date_format"])) ?? namesFormat;
                if (plan.DateFormat == null) plan.DateFormat = format;
                var name = NameLine(d, plan.FamilyName);
                var dates = DatesLine(DeepCarveMapper.Str(d["date_of_birth"]), DeepCarveMapper.Str(d["date_of_death"]), format);
                if (name == null && dates == null) continue;
                var place = Clean(DeepCarveMapper.Str(d["name_placement"]));
                plan.People.Add(new InscriptionPerson
                {
                    Name = name, Dates = dates, Placement = place?.ToLowerInvariant(),
                    First = FirstLine(d), Last = Clean(DeepCarveMapper.Str(d["last_name"])),
                    Date1 = FormatDate(DeepCarveMapper.Str(d["date_of_birth"]), format),
                    Date2 = FormatDate(DeepCarveMapper.Str(d["date_of_death"]), format)
                });
            }
            if (plan.DateFormat == null) plan.DateFormat = namesFormat;

            foreach (var w in Active(data["weddings"], info?["weddings"]))
            {
                var format = Clean(DeepCarveMapper.Str(w["wedding_date_format"])) ?? weddingFormat ?? namesFormat;
                var date = FormatDate(DeepCarveMapper.Str(w["wedding_date"]), format);
                if (date != null) plan.Weddings.Add("Married " + date);
            }

            foreach (var e in Active(data["epitaphs"], info?["epitaphs"]))
            {
                var text = DeepCarveMapper.Str(e["epitaph"]) ?? DeepCarveMapper.Str(e["epitaph_text"]) ?? DeepCarveMapper.Str(e["text"]);
                text = CleanLines(text);
                if (text == null) continue;
                plan.Epitaphs.Add(text);
                plan.EpitaphPlacements.Add(Clean(DeepCarveMapper.Str(e["placement"]))?.ToLowerInvariant());
            }
            return plan;
        }

        /// <summary>The active elements of the order's own list, or of decedent_info's when the order's is empty.</summary>
        private static IEnumerable<JObject> Active(JToken own, JToken fromInfo)
        {
            var list = (own as JArray)?.OfType<JObject>().ToList();
            if (list == null || list.Count == 0) list = (fromInfo as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            foreach (var o in list)
            {
                var active = o["is_active"];
                if (active != null && active.Type == JTokenType.Boolean && !(bool)active) continue;
                yield return o;
            }
        }

        /// <summary>
        /// First, middle and (only when it is not the family name on the stone) last name; a one-letter middle name gets a
        /// period ("John A."); a maiden name follows in parentheses. Null when there is no name.
        /// </summary>
        internal static string NameLine(JObject d, string familyName)
        {
            var first = Clean(DeepCarveMapper.Str(d["first_name"]));
            var middle = Clean(DeepCarveMapper.Str(d["middle_name"]));
            var last = Clean(DeepCarveMapper.Str(d["last_name"]));
            var maiden = Clean(DeepCarveMapper.Str(d["maiden_name"]));
            if (middle != null && middle.Length == 1 && char.IsLetter(middle[0])) middle += ".";
            var parts = new List<string>();
            if (first != null) parts.Add(first);
            if (middle != null) parts.Add(middle);
            if (maiden != null) parts.Add("(" + maiden + ")");
            if (last != null && (familyName == null || !string.Equals(last, familyName, StringComparison.OrdinalIgnoreCase))) parts.Add(last);
            return parts.Count == 0 ? null : string.Join(" ", parts);
        }

        /// <summary>
        /// The first name text Place inscription makes: first, middle (a one-letter middle name gets a period) and the
        /// maiden name in parentheses ("Wren Opal (Thistle)"). Null when there is none of them.
        /// </summary>
        internal static string FirstLine(JObject d)
        {
            var first = Clean(DeepCarveMapper.Str(d["first_name"]));
            var middle = Clean(DeepCarveMapper.Str(d["middle_name"]));
            var maiden = Clean(DeepCarveMapper.Str(d["maiden_name"]));
            if (middle != null && middle.Length == 1 && char.IsLetter(middle[0])) middle += ".";
            var parts = new[] { first, middle, maiden == null ? null : "(" + maiden + ")" }.Where(x => x != null).ToList();
            return parts.Count == 0 ? null : string.Join(" ", parts);
        }

        /// <summary>"June 5, 1940 - May 3, 2020"; a living person (no date of death) "June 5, 1940 -"; null without a birth date.</summary>
        internal static string DatesLine(string born, string died, string format)
        {
            var b = FormatDate(born, format);
            var d = FormatDate(died, format);
            if (b == null && d == null) return null;
            if (b == null) return d;
            return d == null ? b + " -" : b + " - " + d;
        }

        // The date formats DeepCarve's order form offers (names_date_format and wedding_date_format), stored as these
        // words exactly (docs\QuoteIntegration-2026-12-07.md section 10, read on beta 2026-12-07).
        internal const string ShortFormat = "Mon. DD, YYYY";
        internal const string NumberFormat = "MM/DD/YYYY";
        internal const string YearFormat = "YYYY (year only)";

        private static readonly object UnknownLock = new object();
        private static readonly HashSet<string> UnknownSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Where a date format DeepCarve's order form does not offer is noted, once per format and session (the
        /// add-on log; the self-test swaps it so nothing is written). Only the format's words, nothing of the order.</summary>
        internal static Action<string> NoteUnknownFormat = f => Log.Write("inscription: date format \"" + f + "\" is not one of DeepCarve's; written as " + DefaultFormat);

        /// <summary>The self-test starts from no format noted.</summary>
        internal static void ForgetUnknownFormats() { lock (UnknownLock) UnknownSeen.Clear(); }

        /// <summary>
        /// Which of DeepCarve's date formats the order's words name (upper or lower case and extra spaces do not
        /// matter; "YYYY" alone is the year only). No format: <see cref="DefaultFormat"/>, as on the site. Any other
        /// words: <see cref="DefaultFormat"/> too, and the format is noted once.
        /// </summary>
        internal static string KnownFormat(string format)
        {
            var f = Clean(format);
            if (f == null) return DefaultFormat;
            foreach (var k in new[] { DefaultFormat, ShortFormat, NumberFormat, YearFormat })
                if (string.Equals(f, k, StringComparison.OrdinalIgnoreCase)) return k;
            if (string.Equals(f, "YYYY", StringComparison.OrdinalIgnoreCase)) return YearFormat;
            var name = f.Length > 40 ? f.Substring(0, 40) : f;
            bool first;
            lock (UnknownLock) first = UnknownSeen.Add(name);
            if (first) { try { NoteUnknownFormat?.Invoke(name); } catch { } }
            return DefaultFormat;
        }

        /// <summary>
        /// A date of the order (text "YYYY-MM-DD", or the same with a time after it) in the order's date format, with
        /// English month names: "Month D, YYYY" = "February 3, 1931" (no leading zero), "Mon. DD, YYYY" = "Feb. 03, 1931"
        /// (the site's letters: a three-letter month, a period, a two-digit day; September is "Sept. 03, 1931", owner,
        /// 2026-12-09), "MM/DD/YYYY" = "02/03/1931",
        /// "YYYY (year only)" = "1931". No format or an unknown one: "Month D, YYYY" (see <see cref="KnownFormat"/>).
        /// A date that cannot be read is kept as the order gives it. Null for no date.
        /// </summary>
        internal static string FormatDate(string value, string format)
        {
            var v = Clean(value);
            if (v == null) return null;
            var m = Regex.Match(v, @"^(\d{4})-(\d{1,2})-(\d{1,2})(?:$|[T\s])");
            if (!m.Success) return v;
            int y = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), mo = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                da = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            if (mo < 1 || mo > 12 || da < 1 || da > DateTime.DaysInMonth(Math.Max(1, Math.Min(9999, y)), mo)) return v;

            var en = CultureInfo.GetCultureInfo("en-US").DateTimeFormat;
            var inv = CultureInfo.InvariantCulture;
            var year = y.ToString("0000", inv);
            switch (KnownFormat(format))
            {
                // short September is "Sept." (owner, 2026-12-09: SEPT. everywhere dates are written, as in DateText.Short)
                case ShortFormat: return (mo == 9 ? "Sept" : en.GetAbbreviatedMonthName(mo)) + ". " + da.ToString("00", inv) + ", " + year;
                case NumberFormat: return mo.ToString("00", inv) + "/" + da.ToString("00", inv) + "/" + year;
                case YearFormat: return year;
                default: return en.GetMonthName(mo) + " " + da.ToString(inv) + ", " + year;
            }
        }

        private static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            return Regex.Replace(s.Trim(), @"[ \t]+", " ");
        }

        /// <summary>Text with its line breaks kept (each line tidied, empty lines dropped); null when empty.</summary>
        private static string CleanLines(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var lines = s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(Clean).Where(l => l != null).ToList();
            return lines.Count == 0 ? null : string.Join("\n", lines);
        }
    }
}
