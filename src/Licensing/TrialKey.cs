using System.Text;

namespace DeepCarve.Licensing
{
    /// <summary>The key people type: DCT- and three groups of four from <see cref="Letters"/> (docs\trial-key.md).</summary>
    public static class TrialKey
    {
        /// <summary>No 0/O, 1/I/L, U.</summary>
        public const string Letters = "23456789ABCDEFGHJKMNPQRSTVWXYZ";

        /// <summary>
        /// "DCT-7K3P-9QXM-2HFD" from what was typed (any case, with or without dashes or spaces), or null when it is not a
        /// key. The "DCT" may be left out. The website's rule exactly (deepcarve.design lib\keys.js normalizeKey: upper
        /// case, every dash and white space taken out, a leading DCT taken off, then 12 of <see cref="Letters"/>).
        /// </summary>
        public static string Normalize(string typed)
        {
            if (string.IsNullOrWhiteSpace(typed)) return null;
            var sb = new StringBuilder();
            foreach (var c in typed.ToUpperInvariant())
            {
                if (c == '-' || char.IsWhiteSpace(c)) continue;
                sb.Append(c);
            }
            var s = sb.ToString();
            if (s.StartsWith("DCT")) s = s.Substring(3);
            if (s.Length != 12) return null;
            foreach (var c in s) if (Letters.IndexOf(c) < 0) return null;
            return "DCT-" + s.Substring(0, 4) + "-" + s.Substring(4, 4) + "-" + s.Substring(8, 4);
        }
    }
}
