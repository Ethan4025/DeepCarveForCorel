using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DeepCarve.Corel.Tools
{
    /// <summary>A status word and its color class: "ok" green, "warn" orange-yellow, "bad" red, "off" gray.</summary>
    internal sealed class WindowWord
    {
        public string word, cls;
        public WindowWord(string word, string cls) { this.word = word; this.cls = cls; }
    }

    /// <summary>
    /// The window's status words: always a word and a color, never a color alone (build plan 5.8). This is the only table:
    /// the host sends each status as {word, cls}, and the start message sends <see cref="Words"/> (lists.statusWords) for
    /// the words the page shows by itself (ui\window\status.js). The self-test checks each word has one class.
    /// </summary>
    internal static class WindowStatus
    {
        public const string Ok = "ok", Warn = "warn", Bad = "bad", Off = "off";

        public static readonly Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Fits"] = Ok, ["Fine"] = Ok, ["On"] = Ok, ["Open"] = Ok, ["Sent"] = Ok, ["Closed"] = Ok,
            ["Crowded"] = Warn, ["Roomy"] = Warn, ["Not sent"] = Warn, ["Unlocked"] = Warn,
            ["Too small"] = Bad, ["Problems"] = Bad, ["Can't change"] = Bad,
            ["Off"] = Off, ["Checking…"] = Off, ["No order"] = Off, ["Locked"] = Off, ["Locked layer"] = Off,
        };

        private static readonly (Regex Re, string Cls)[] Patterns =
        {
            (new Regex(@"^\d[\d,]* open$"), Warn),
            (new Regex(@"^\d[\d,]* families$"), Warn),
            (new Regex(@"^Over by \d[\d,]*$"), Warn),
        };

        /// <summary>The class of a word, or null when the word is not a status word.</summary>
        public static string ClassOf(string word)
        {
            if (word == null) return null;
            if (Words.TryGetValue(word, out var c)) return c;
            foreach (var p in Patterns) if (p.Re.IsMatch(word)) return p.Cls;
            return null;
        }

        public static WindowWord Of(string word) => new WindowWord(word, ClassOf(word) ?? Off);

        /// <summary>The order statuses' own colors, the same as the DeepCarve Orders list (ui\app.css .dot[data-status]).</summary>
        public const string Blue = "blue", Navy = "navy", Teal = "teal";

        /// <summary>
        /// A signed-in order's own DeepCarve status, in the order list's words: Revise orange-yellow (the window's own warn,
        /// close to the list's amber), Design uploaded blue, Confirmed navy, Production / Ready to Ship / Ready to Deliver
        /// teal (these three exactly the list's), Delivered green (the window's own ok, close to the list's). Kept apart
        /// from <see cref="Words"/> (the page's own words). A status DeepCarve adds later shows as it is written, gray.
        /// </summary>
        public static readonly Dictionary<string, string> OrderWords = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Revise"] = Warn, ["Design uploaded"] = Blue, ["Confirmed"] = Navy,
            ["Production"] = Teal, ["Ready to Ship"] = Teal, ["Ready to Deliver"] = Teal, ["Delivered"] = Ok,
        };

        /// <summary>An order's status word and color, from the status as DeepCarve writes it ("DesignUploaded" ->
        /// "Design uploaded", blue); null when there is none.</summary>
        public static WindowWord Order(string state)
        {
            var word = Connection.DeepCarveMapper.SiteStatus(state);
            if (word == null) return null;
            return new WindowWord(word, OrderWords.TryGetValue(word, out var c) ? c : Off);
        }

        /// <summary>"2 open" for open lines, "Closed" for none.</summary>
        public static WindowWord OpenLines(int open) => Of(open <= 0 ? "Closed" : open.ToString("#,0", CultureInfo.InvariantCulture) + " open");

        /// <summary>"Fine" when the stone has no more font families than the shop allows, else "3 families".</summary>
        public static WindowWord Families(int families, int limit) =>
            Of(limit > 0 && families > limit ? families.ToString(CultureInfo.InvariantCulture) + " families" : "Fine");

        /// <summary>"Fits" when the letter height is at least the smallest the cut allows, else "Too small"; null when unknown.</summary>
        public static WindowWord Smallest(double? letterSize, double minimum)
        {
            if (letterSize == null || minimum <= 0) return null;
            return Of(letterSize.Value + 1e-6 >= minimum ? "Fits" : "Too small");
        }
    }
}
