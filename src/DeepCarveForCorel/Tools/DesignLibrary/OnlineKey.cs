using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The design library key of an install signed in to deepcarve.online: "online &lt;organization id&gt; &lt;token&gt;" (sent as
    /// X-DC-Key; deepcarve.design checks the token with deepcarve.online and never keeps it). The token changes every hour,
    /// so what the cache is locked with is the stable part, "online &lt;organization id&gt;".
    /// </summary>
    internal static class OnlineKey
    {
        internal const string Prefix = "online ";
        internal static string Make(string org, string token) => Prefix + org + " " + token;
        /// <summary>The deepcarve.online sign-in of this add-in right now: its organization id and a token that has not run
        /// out. False when not signed in (no network, no refresh). Never throws.</summary>
        internal static bool Current(out string org, out string token)
        {
            org = token = null;
            try
            {
                var s = AddonRuntime.Session;
                token = s?.CurrentToken();
                org = s?.Account?.OrgId?.Trim();
                if (string.IsNullOrWhiteSpace(token) || token.Contains(" ") || string.IsNullOrEmpty(org)) { org = token = null; return false; }
                foreach (var ch in org) if (ch < '0' || ch > '9') { org = token = null; return false; }
                return true;
            }
            catch { org = token = null; return false; }
        }
        /// <summary>The library key when signed in, carrying this install's own key too (deepcarve.design then files the
        /// user under the organization their sign-in proves). <paramref name="ownKey"/> null: the sign-in alone.</summary>
        internal static string WithOwnKey(string org, string token, string ownKey)
            => Make(org, token) + (string.IsNullOrWhiteSpace(ownKey) || ownKey.Contains(" ") ? "" : " " + ownKey.Trim());
        internal static bool Is(string key) => key != null && key.StartsWith(Prefix, StringComparison.Ordinal);
        /// <summary>The part of a key that stays the same from one sign-in to the next.</summary>
        internal static string Stable(string key)
        {
            if (!Is(key)) return key;
            var rest = key.Substring(Prefix.Length);
            var sp = rest.IndexOf(' ');
            return sp > 0 ? Prefix + rest.Substring(0, sp) : key;
        }
    }

    /// <summary>This PC's id for the design library (font installs, download log): a hash of Windows' own machine id,
    /// readable without administrator rights. Null when Windows does not give one.</summary>
    internal static class PcId
    {
        private static string _value;
        internal static string Value
        {
            get
            {
                if (_value != null) return _value;
                try
                {
                    using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                    {
                        var g = k?.GetValue("MachineGuid") as string;
                        if (string.IsNullOrWhiteSpace(g)) return null;
                        using (var sha = SHA256.Create())
                            _value = "pc-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("deepcarve-library:" + g.Trim().ToLowerInvariant()))).Replace("-", "").Substring(0, 40).ToLowerInvariant();
                    }
                }
                catch { return null; }
                return _value;
            }
        }
    }
}
