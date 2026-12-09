using System;
using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.Proofs
{
    /// <summary>
    /// The shop-wide settings of the proof info bar's customer approval block (one for the whole shop, owner 2026-12-06):
    /// its heading, the approval sentence, the lines to sign, the small footer sentence and where the block sits.
    /// Empty heading, sentence or footer: left off. No lines: no signature lines.
    ///
    /// Read by <see cref="ProofInfoBar"/> when it draws. The values below are the starting values (what the bar said
    /// before these settings existed), used while nothing is saved, so the bar is right even before
    /// <see cref="Settings"/> is listed by the tool catalog.
    /// </summary>
    public static class ProofInfoBarSettings
    {
        public const string HeadingKey = "proofs.approval-heading";
        public const string SentenceKey = "proofs.approval-sentence";
        public const string LinesKey = "proofs.approval-lines";
        public const string FooterKey = "proofs.approval-footer";
        public const string PlaceKey = "proofs.approval-place";

        public const string StartHeading = "CUSTOMER APPROVAL";
        public const string StartSentence = "Please check spelling, dates, sizes and layout. Sign to approve this proof as shown.";
        public const string StartLines = "Signature\nDate";
        /// <summary>The starting lines to sign, as the Settings page shows them (one per line).</summary>
        public static List<string> StartLineList => new List<string> { "Signature", "Date" };
        public const string StartFooter = "Approve through email or sign and return to your local dealer. Ask for changes with the buttons in the proof email.";

        public const string RightColumn = "Right column";
        public const string AlongBottom = "Along the bottom";
        public static readonly string[] Places = { RightColumn, AlongBottom };

        /// <summary>"CUSTOMER APPROVAL", or null when the setting is empty.</summary>
        public static string Heading => Clean(ToolSettings.Text(HeadingKey, StartHeading));

        /// <summary>The approval sentence, or null when the setting is empty.</summary>
        public static string Sentence => Clean(ToolSettings.Text(SentenceKey, StartSentence));

        /// <summary>The small sentence under the block, or null when the setting is empty.</summary>
        public static string Footer => Clean(ToolSettings.Text(FooterKey, StartFooter));

        /// <summary>True: the approval block runs along the bottom of the bar; false: it is the right column (as before).</summary>
        public static bool IsAlongBottom
        {
            get
            {
                var v = Clean(ToolSettings.Text(PlaceKey, RightColumn)) ?? "";
                return v.Equals(AlongBottom, StringComparison.OrdinalIgnoreCase) || v.IndexOf("bottom", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        /// <summary>
        /// The lines to sign ("Signature", "Date" ...), in order, at most 8 (a name given twice gives two lines). The Settings
        /// page saves them as a list (its list box, one per line); text saved earlier is still read: one per line, or the
        /// names separated by commas or "|".
        /// </summary>
        public static List<string> Lines
        {
            get
            {
                var list = ToolSettings.Get<List<string>>(LinesKey);
                if (list == null) list = SplitLines(ToolSettings.Text(LinesKey, StartLines));
                // the same name twice is kept: "Signature, Signature, Date" for two family members
                return list.Select(Clean).Where(x => x != null).Take(8).ToList();
            }
        }

        /// <summary>One name per line; text with no line breaks (saved earlier as text) is split on commas, "|" or ";".</summary>
        internal static List<string> SplitLines(string text)
        {
            text = text ?? "";
            var marks = text.IndexOfAny(new[] { '\r', '\n' }) >= 0 ? new[] { '\r', '\n' } : new[] { ',', '|', ';' };
            return text.Split(marks, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }

        /// <summary>Text with its spaces made single, or null when empty (also used by the info bar itself).</summary>
        internal static string Clean(string s) => string.IsNullOrWhiteSpace(s) ? null : System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();

        /// <summary>The five settings, for the Settings page (Proofs tab, group "Proof info bar": the group's
        /// <c>{ prefix: "proofs." }</c> row takes them, and its "Info bar:" label start is left off there).</summary>
        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = HeadingKey, Group = "Proofs", Label = "Info bar: approval heading", Unit = "", Kind = "text", DefaultText = StartHeading,
                Help = "The heading over the customer's signature lines. Leave it empty to leave the heading off."
            };
            yield return new SettingDef
            {
                Key = SentenceKey, Group = "Proofs", Label = "Info bar: approval sentence", Unit = "", Kind = "text", DefaultText = StartSentence,
                Help = "What the customer is asked to check before signing. Leave it empty to leave it off."
            };
            yield return new SettingDef
            {
                Key = LinesKey, Group = "Proofs", Label = "Info bar: lines to sign", Unit = "", Kind = "list",
                Help = "The lines the customer signs or fills in, one per line, for example Signature, Printed name, Date and Dealer. At most 8. Leave it empty for no signature lines."
            };
            yield return new SettingDef
            {
                Key = FooterKey, Group = "Proofs", Label = "Info bar: approval footer", Unit = "", Kind = "text", DefaultText = StartFooter,
                Help = "A small sentence under the approval block, for example how to send the approval back. The printed proof sheet ends with the same sentence. Leave it empty to leave it off."
            };
            yield return new SettingDef
            {
                Key = PlaceKey, Group = "Proofs", Label = "Info bar: where the approval sits", Unit = "", Kind = "choice", Options = Places, DefaultText = RightColumn,
                Help = "Right column: beside the granite table, as before. Along the bottom: across the whole width of the bar, with the lines to sign side by side. Tall artwork keeps one column either way."
            };
        }
    }
}
