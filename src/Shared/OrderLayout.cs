using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// "Check order layout" (DeepCarve Files, More menu; docs\OrderLayout_Probe.md): turns DeepCarve's answer to
// GET /v1/order/{order_number} into a LAYOUT ONLY - which keys there are, what kind of value each holds, how long the
// texts are and how many elements the lists have. No value of the order is kept: names, dates, epitaphs, addresses,
// e-mails, phone numbers, prices and notes all become { type, length }. The only words kept are short samples of
// format fields (date-format letters only, e.g. names_date_format "MMMM D, YYYY") and of status-like fields (one
// lower- or upper-case code word such as "in_progress", and only when that word is in no other text of the order).
// Key names that look like data (a date, an e-mail, a Capitalised name, a word found in the order's texts) become #keyN.
//
// Compiled into DeepCarveFiles.exe (linked by its .csproj) and, through src\Shared\*.cs, into tools\check-build.ps1's
// DeepCarve.dll, where OrderLayoutSelfTest below is the self-test.

namespace DeepCarve.Shared
{
    internal static class OrderLayout
    {
        public const int MaxSample = 40;          // a sample is shorter than this
        public const int ArrayElements = 3;       // the shape of a list is merged from its first three elements
        private const int MaxDepth = 32;

        // enum-like keys whose short value may be kept as a sample (see SampleKey)
        private static readonly HashSet<string> EnumWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "status", "type", "kind", "role", "state" };

        // a key name that is a plain field name: starts with a lower-case letter or '_' (DeepCarve's keys are snake_case
        // such as first_name); anything else (an id, a date, an e-mail, a Capitalised name used as a key) is not written
        private static readonly Regex PlainKey = new Regex(@"^[a-z_][A-Za-z0-9_]{0,39}$", RegexOptions.CultureInvariant);
        // a sample under a ...format key: date/time format letters and punctuation only (MMMM D, YYYY / MM/DD/YYYY)
        private static readonly Regex FormatSample = new Regex(@"^[MDYHhmsAa ,./:\-]+$", RegexOptions.CultureInvariant);
        // a sample under an enum-like key: ONE code-style token, all lower case or all upper case (in_progress, VERSE).
        // A Capitalised word ("Father", "Nana", "Archie") is not kept: it may be a name or a nickname.
        private static readonly Regex EnumSample = new Regex(@"^(?:[a-z][a-z_\-]{0,23}|[A-Z][A-Z_\-]{0,23})$", RegexOptions.CultureInvariant);
        private static readonly Regex Words = new Regex(@"[A-Za-z]{3,}", RegexOptions.CultureInvariant);
        private static readonly Regex KeyParts = new Regex(@"[A-Z]?[a-z]+|[A-Z]+(?![a-z])", RegexOptions.CultureInvariant);

        // common field words: a key part that is one of these is not hidden just because the same word is in some text
        private static readonly HashSet<string> FieldWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "name", "names", "first", "last", "middle", "maiden", "nick", "nickname", "full", "family", "date", "dates",
            "birth", "death", "born", "died", "order", "orders", "number", "text", "type", "status", "format", "line",
            "city", "state", "zip", "postal", "code", "email", "phone", "price", "total", "notes", "note", "created",
            "updated", "address", "title", "kind", "role", "info", "data", "year", "month", "day", "time", "item",
            "items", "stone", "color", "size", "font", "side", "front", "back", "message", "success", "the", "and", "for",
        };

        /// <summary>What the whole answer holds, used only to decide what to hide; never written.</summary>
        private sealed class Seen
        {
            public readonly HashSet<string> Words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> FreeText = new List<string>();   // string values that are not themselves samples
        }

        /// <summary>
        /// The redacted layout of DeepCarve's answer. <paramref name="body"/> is read here only and never copied into the
        /// result. Null when the body is not JSON.
        /// </summary>
        public static JObject Describe(int httpStatus, string body)
        {
            JToken root;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(body ?? "")) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal, MaxDepth = 64 })
                    root = JToken.ReadFrom(reader);
            }
            catch (JsonException) { return null; }

            var seen = new Seen();
            Collect(root, null, seen, 0);
            var result = new JObject
            {
                ["probe"] = "order-layout",
                ["version"] = 2,
                ["httpStatus"] = httpStatus,
                ["topLevelKeys"] = root is JObject top ? new JArray(KeyNames(top, seen)) : new JArray(),
            };
            if (root is JObject o && o["data"] is JObject data) result["dataKeys"] = new JArray(KeyNames(data, seen));
            result["layout"] = Shape(root, null, 0, seen);
            seen.Words.Clear(); seen.FreeText.Clear();
            return result;
        }

        /// <summary>True when DeepCarve's answer says the order is not there (404, success false, or no data).</summary>
        public static bool NotFound(int httpStatus, string body)
        {
            if (httpStatus == 404) return true;
            if (httpStatus < 200 || httpStatus >= 300) return false;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(body ?? "")) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 })
                {
                    if (!(JToken.ReadFrom(reader) is JObject o)) return false;
                    if (o["success"] != null && o["success"].Type == JTokenType.Boolean && !(bool)o["success"]) return true;
                    if (o.Property("data") != null)
                    {
                        var d = o["data"];
                        return d == null || d.Type == JTokenType.Null || (d is JContainer c && !c.HasValues);
                    }
                    return false;
                }
            }
            catch (JsonException) { return false; }
        }

        private static void Collect(JToken t, string key, Seen seen, int depth)
        {
            if (t == null || depth > MaxDepth) return;
            if (t is JObject o)
            {
                foreach (var p in o.Properties()) Collect(p.Value, p.Name, seen, depth + 1);
                return;
            }
            if (t is JArray a)
            {
                foreach (var item in a) Collect(item, key, seen, depth + 1);
                return;
            }
            if (t.Type == JTokenType.String || t.Type == JTokenType.Date || t.Type == JTokenType.Guid || t.Type == JTokenType.Uri || t.Type == JTokenType.TimeSpan)
            {
                var s = t.Type == JTokenType.String ? (string)t : t.ToString();
                if (string.IsNullOrEmpty(s)) return;
                foreach (Match m in Words.Matches(s)) seen.Words.Add(m.Value);
                if (!(SampleKey(key) && SampleValue(key, s))) seen.FreeText.Add(s);   // everything that is not itself a sample
            }
        }

        private static IEnumerable<string> KeyNames(JObject o, Seen seen)
        {
            int odd = 0;
            foreach (var p in o.Properties()) yield return SafeKey(p.Name, ref odd, seen);
        }

        private static string SafeKey(string name, ref int odd, Seen seen)
            => PlainKey.IsMatch(name ?? "") && !LooksLikeData(name, seen) ? name : "#key" + (++odd);

        // digits/underscores only (an order number or a year), or a part of the key (split at '_' and camelCase) that
        // is also a word in some text of the answer and is not a common field word: a map keyed by a person's name or
        // a family slug ("quillfeather_family" when a last_name is "Quillfeather") is hidden
        private static bool LooksLikeData(string name, Seen seen)
        {
            if (name.All(ch => char.IsDigit(ch) || ch == '_')) return true;
            foreach (Match m in KeyParts.Matches(name))
                if (m.Value.Length >= 3 && !FieldWords.Contains(m.Value) && seen.Words.Contains(m.Value)) return true;
            return false;
        }

        /// <summary>A key whose short value may be shown: it ends with "format", or is (or ends with _) status, type, kind, role or state.</summary>
        public static bool SampleKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (key.EndsWith("format", StringComparison.OrdinalIgnoreCase)) return true;
            if (EnumWords.Contains(key)) return true;
            int u = key.LastIndexOf('_');
            return u >= 0 && EnumWords.Contains(key.Substring(u + 1));
        }

        /// <summary>
        /// A value that may be kept as a sample under <paramref name="key"/> (already a SampleKey): under a ...format key
        /// only date/time format letters and punctuation with a D or Y in it; under an enum-like key one lower- or
        /// upper-case code word (no spaces, no digits, under 25 characters).
        /// </summary>
        public static bool SampleValue(string key, string v)
        {
            if (string.IsNullOrEmpty(v) || v.Length >= MaxSample || string.IsNullOrEmpty(key)) return false;
            if (key.EndsWith("format", StringComparison.OrdinalIgnoreCase))
                return FormatSample.IsMatch(v) && (v.IndexOf('D') >= 0 || v.IndexOf('Y') >= 0);
            return EnumSample.IsMatch(v);
        }

        // a sample is dropped when the same word is also inside some free text of the answer (a name, a note, an epitaph)
        private static bool InFreeText(string v, Seen seen)
            => seen.FreeText.Any(f => f.IndexOf(v, StringComparison.OrdinalIgnoreCase) >= 0);

        private static JObject Shape(JToken t, string key, int depth, Seen seen)
        {
            if (depth > MaxDepth) return new JObject { ["type"] = "deep" };
            switch (t?.Type ?? JTokenType.Null)
            {
                case JTokenType.Object:
                {
                    var keys = new JObject();
                    int odd = 0;
                    foreach (var p in ((JObject)t).Properties())
                        keys[SafeKey(p.Name, ref odd, seen)] = Shape(p.Value, p.Name, depth + 1, seen);
                    return new JObject { ["type"] = "object", ["keys"] = keys };
                }
                case JTokenType.Array:
                {
                    var a = (JArray)t;
                    JObject el = null;
                    foreach (var item in a.Take(ArrayElements))
                        el = el == null ? Shape(item, key, depth + 1, seen) : Merge(el, Shape(item, key, depth + 1, seen));
                    var r = new JObject { ["type"] = "array", ["count"] = a.Count };
                    if (el != null) r["element"] = el;
                    return r;
                }
                case JTokenType.String:
                case JTokenType.Date:
                case JTokenType.Guid:
                case JTokenType.Uri:
                case JTokenType.TimeSpan:
                {
                    var s = t.Type == JTokenType.String ? (string)t : t.ToString();
                    var r = new JObject { ["type"] = "string", ["length"] = s.Length };
                    if (SampleKey(key) && SampleValue(key, s) && !InFreeText(s, seen)) r["samples"] = new JArray(s);
                    return r;
                }
                case JTokenType.Integer:
                    return new JObject { ["type"] = "number", ["integer"] = true };
                case JTokenType.Float:
                    return new JObject { ["type"] = "number", ["integer"] = false };
                case JTokenType.Boolean:
                    return new JObject { ["type"] = "boolean" };
                case JTokenType.Null:
                case JTokenType.Undefined:
                    return new JObject { ["type"] = "null" };
                default:
                    return new JObject { ["type"] = "other" };
            }
        }

        /// <summary>Two shapes of list elements as one: objects get every key of both, texts their shortest and longest length.</summary>
        private static JObject Merge(JObject a, JObject b)
        {
            var ta = (string)a["type"]; var tb = (string)b["type"];
            if (ta == "mixed") return AddVariant(a, b);
            if (tb == "mixed") return AddVariant(b, a);
            if (ta != tb)
            {
                // a field that is sometimes null keeps its real shape, marked nullable
                if (tb == "null") { var c = (JObject)a.DeepClone(); c["nullable"] = true; return c; }
                if (ta == "null") { var c = (JObject)b.DeepClone(); c["nullable"] = true; return c; }
                return AddVariant(new JObject { ["type"] = "mixed", ["variants"] = new JArray(a.DeepClone()) }, b);
            }
            var r = (JObject)a.DeepClone();
            if (b["nullable"] != null) r["nullable"] = true;
            switch (ta)
            {
                case "object":
                {
                    var ka = (JObject)r["keys"]; var kb = (JObject)b["keys"];
                    foreach (var p in kb.Properties())
                        ka[p.Name] = ka[p.Name] is JObject had ? Merge(had, (JObject)p.Value) : p.Value.DeepClone();
                    break;
                }
                case "array":
                    r["count"] = Math.Max((int)a["count"], (int)b["count"]);
                    r["countMin"] = Math.Min((int?)a["countMin"] ?? (int)a["count"], (int?)b["countMin"] ?? (int)b["count"]);
                    if (b["element"] is JObject eb) r["element"] = r["element"] is JObject ea ? Merge(ea, eb) : eb.DeepClone();
                    break;
                case "string":
                {
                    int la = (int)a["length"], lb = (int)b["length"];
                    r["length"] = Math.Max(la, lb);
                    r["lengthMin"] = Math.Min((int?)a["lengthMin"] ?? la, (int?)b["lengthMin"] ?? lb);
                    var samples = new List<string>();
                    foreach (var s in (a["samples"] as JArray ?? new JArray()).Concat(b["samples"] as JArray ?? new JArray()))
                        if (!samples.Contains((string)s)) samples.Add((string)s);
                    if (samples.Count > 0) r["samples"] = new JArray(samples); else r.Remove("samples");
                    break;
                }
                case "number":
                    r["integer"] = (bool)a["integer"] && (bool)b["integer"];
                    break;
            }
            return r;
        }

        // a mixed shape lists each kind once; a mixed b is flattened into its variants (no mixed inside mixed)
        private static JObject AddVariant(JObject mixed, JObject b)
        {
            var r = (JObject)mixed.DeepClone();
            var v = (JArray)r["variants"];
            var add = (string)b["type"] == "mixed" ? ((JArray)b["variants"]).OfType<JObject>() : new[] { b };
            foreach (var x in add)
                if (!v.Any(y => (string)y["type"] == (string)x["type"])) v.Add(x.DeepClone());
            return r;
        }
    }
}

namespace DeepCarve.Corel.Tools
{
    using DeepCarve.Shared;

    /// <summary>
    /// The self-test of the order layout (DeepCarve.Shared.OrderLayout): a made-up order with names, dates, an epitaph,
    /// an address, an e-mail, a phone number and prices. No value of it may appear in the layout, except the allowed
    /// format and status samples. No network call; nothing is written.
    /// </summary>
    internal static class OrderLayoutSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }

            const string fake = @"{
  ""success"": true,
  ""data"": {
    ""order_number"": ""9999-26-0042"",
    ""order_status"": ""in_progress"",
    ""status"": ""In Progress"",
    ""family_name"": ""Zebedeeson"",
    ""last_name"": ""Quillfeather"",
    ""email"": ""marigold.q@example.test"",
    ""phone"": ""(555) 010-7788"",
    ""total_price"": 4321.55,
    ""quantity"": 3,
    ""rush"": false,
    ""notes"": null,
    ""inscription_notes"": ""Please carve the rose like the old Brambleworth stone"",
    ""address"": { ""line1"": ""17 Thistledown Lane"", ""city"": ""Wexmoor"", ""zip"": ""99001"" },
    ""created_at"": ""2026-11-30T14:05:00.000Z"",
    ""decedent_info"": { ""names_date_format"": ""MMMM D, YYYY"", ""date_format"": ""MM/DD/YYYY"", ""nick_format"": ""Mama"" },
    ""decedents"": [
      { ""first_name"": ""Archibald"", ""last_name"": ""Quillfeather"", ""birth_date"": ""1931-04-09"", ""death_date"": ""2026-10-02"", ""role"": ""Father"" },
      { ""first_name"": ""Henrietta"", ""middle_name"": ""Opaline"", ""last_name"": ""Quillfeather"", ""birth_date"": ""1934-08-21"", ""death_date"": null, ""role"": ""Wife of Archibald"" },
      { ""first_name"": ""Cornelius"", ""last_name"": ""Quillfeather"", ""birth_date"": ""1960-01-01"", ""age"": 66, ""role"": ""Nana"" },
      { ""first_name"": ""Fourthperson"", ""last_name"": ""Nevermet"", ""role"": ""husband"" }
    ],
    ""epitaphs"": [ { ""text"": ""Forever in our hearts beneath the willow"", ""type"": ""verse"", ""epitaph_type"": ""In Loving Memory"" } ],
    ""weddings"": [ { ""date"": ""June 7, 1955"", ""type"": ""wedding"", ""kind"": ""rose"", ""relationship_type"": ""Husband of Ruth"" } ],
    ""by_person"": { ""Archibald"": { ""x"": 1 }, ""quillfeather_family"": { ""x"": 2 }, ""smith_john"": { ""x"": 3 } },
    ""friends"": [ ""John Smith"" ],
    ""2026-12-01"": ""keyed by a date"",
    ""marigold@example.test"": 1
  }
}";
            var layout = OrderLayout.Describe(200, fake);
            Check(layout != null, "the made-up order was not read as JSON");
            if (layout == null) return fails;
            var text = layout.ToString(Formatting.None);

            // every text value of the made-up order (and every number) must be absent
            var allowed = new HashSet<string> { "MMMM D, YYYY", "MM/DD/YYYY", "in_progress", "verse", "wedding" };
            void Walk(JToken t)
            {
                if (t is JValue v && v.Value != null && !(v.Value is bool))
                {
                    var s = Convert.ToString(v.Value, System.Globalization.CultureInfo.InvariantCulture);
                    if (s.Length >= 3 && !allowed.Contains(s) && text.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0)
                        fails.Add("a value of the order is in the layout: \"" + s + "\"");
                }
                foreach (var c in t.Children()) Walk(c);
            }
            Walk(JToken.Parse(fake));
            foreach (var word in new[] { "Quillfeather", "Archibald", "Henrietta", "Opaline", "Zebedeeson", "Thistledown", "Wexmoor",
                                         "marigold", "example.test", "willow", "Brambleworth", "4321", "1931", "2026-10-02", "555", "Nevermet",
                                         "Fourthperson", "Father", "Wife of", "Nana", "Mama", "Loving", "Ruth", "smith", "john", "rose", "In Progress" })
                Check(text.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0, "a value of the order is in the layout: " + word);

            // samples: only format strings and lower-case code words; free text, Capitalised words and words found in
            // other text of the order are not samples
            var data = (JObject)layout["layout"]["keys"]["data"]["keys"];
            Check((string)data["decedent_info"]["keys"]["names_date_format"]["samples"]?[0] == "MMMM D, YYYY", "names_date_format sample missing");
            Check((string)data["decedent_info"]["keys"]["date_format"]["samples"]?[0] == "MM/DD/YYYY", "date_format sample missing");
            Check(data["decedent_info"]["keys"]["nick_format"]["samples"] == null, "a word under a format key was kept as a sample");
            Check((string)data["order_status"]["samples"]?[0] == "in_progress", "order_status sample missing");
            Check(data["status"]["samples"] == null, "a status with a space was kept as a sample");
            Check(data["family_name"]["samples"] == null && data["email"]["samples"] == null && data["phone"]["samples"] == null,
                  "a name, e-mail or phone number was kept as a sample");
            Check(data["order_number"]["samples"] == null && data["created_at"]["samples"] == null, "an order number or date was kept as a sample");
            var epi = (JObject)data["epitaphs"]["element"]["keys"];
            Check((string)epi["type"]["samples"]?[0] == "verse", "epitaph type sample missing");
            Check(epi["epitaph_type"]["samples"] == null, "a free-text epitaph_type was kept as a sample");
            var wed = (JObject)data["weddings"]["element"]["keys"];
            Check(wed["kind"]["samples"] == null, "a sample that is also in a note was kept");
            Check(wed["relationship_type"]["samples"] == null, "a free-text relationship_type was kept as a sample");
            Check((int)data["family_name"]["length"] == 10, "string length not kept");
            Check((string)data["total_price"]["type"] == "number" && (bool)data["total_price"]["integer"] == false, "price shape wrong");
            Check((string)data["rush"]["type"] == "boolean" && (string)data["notes"]["type"] == "null", "boolean / null shape wrong");

            // lists: the count, and the merged shape of the first three elements only
            var dec = (JObject)data["decedents"];
            Check((int)dec["count"] == 4, "decedents count wrong");
            var dk = (JObject)dec["element"]["keys"];
            Check(dk["middle_name"] != null && dk["age"] != null, "the keys of elements 2 and 3 were not merged");
            Check(dk["death_date"]?["nullable"] != null, "a sometimes-null field is not marked nullable");
            Check((int)dk["first_name"]["lengthMin"] == 9 && (int)dk["first_name"]["length"] == 9, "merged string lengths wrong");
            Check(dk["role"]["samples"] == null, "a Capitalised or free-text role was kept as a sample");

            // keys that are data (a date, an e-mail, a person's name or a family slug) are not written; field names are
            var bp = (JObject)data["by_person"]["keys"];
            Check(bp.Properties().All(p => p.Name.StartsWith("#key")) && bp.Count == 3, "a name-keyed map kept its names as keys");
            Check(data["birth_date"] == null && dk["birth_date"] != null && dk["death_date"] != null && data["inscription_notes"] != null,
                  "a plain field name was hidden");
            Check(text.IndexOf("2026-12-01", StringComparison.Ordinal) < 0, "a date used as a key was written");
            Check(((JArray)layout["topLevelKeys"]).Select(k => (string)k).SequenceEqual(new[] { "success", "data" }), "top-level keys wrong");
            Check((int)layout["httpStatus"] == 200, "HTTP status not kept");

            // a list whose entries differ in kind: one flat mixed shape
            var mixed = OrderLayout.Describe(200, "{\"a\":[[true],[1,\"x\"],[2,[3]]],\"b\":[1,\"x\",[1,\"y\"]]}");
            bool nested = false;
            void FindNested(JToken t)
            {
                if (t is JObject m && (string)m["type"] == "mixed" && m["variants"] is JArray vs && vs.Any(x => (string)x["type"] == "mixed")) nested = true;
                foreach (var c in t.Children()) FindNested(c);
            }
            if (mixed != null) FindNested(mixed);
            Check(mixed != null && !nested, "a mixed shape nested in a mixed shape");

            // not found, and an answer that is not JSON
            Check(OrderLayout.NotFound(404, "{}"), "404 is not 'not found'");
            Check(OrderLayout.NotFound(200, "{\"success\":false,\"message\":\"Order not found\"}"), "success:false is not 'not found'");
            Check(OrderLayout.NotFound(200, "{\"success\":true,\"data\":null}"), "data:null is not 'not found'");
            Check(!OrderLayout.NotFound(200, fake), "a real order counted as 'not found'");
            Check(OrderLayout.Describe(200, "<html>maintenance</html>") == null, "an HTML page was read as JSON");
            return fails;
        }
    }
}
