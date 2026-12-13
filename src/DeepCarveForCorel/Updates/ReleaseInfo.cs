using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Updates
{
    /// <summary>
    /// release.json, the small file published beside DeepCarveSetup.exe in each release (owner, 2026-12-09; written by
    /// tools\publish-release.ps1): { version, channel, file, sha256, size, date, notes }. The add-on downloads the setup
    /// only when its size and SHA-256 check code match this file.
    /// </summary>
    internal sealed class ReleaseInfo
    {
        /// <summary>The one file a release carries for the add-on to install.</summary>
        public const string SetupFile = "DeepCarveSetup.exe";
        /// <summary>The file that describes it.</summary>
        public const string InfoFile = "release.json";

        public string Version { get; set; }
        public string Channel { get; set; }
        public string File { get; set; }
        public string Sha256 { get; set; }
        public string Notes { get; set; }
        public string Date { get; set; }
        public long Size { get; set; }

        /// <summary>Reads release.json. Null (and <paramref name="error"/>) when it has no version, is not for
        /// DeepCarveSetup.exe, has no 64-character SHA-256 or no size.</summary>
        public static ReleaseInfo Parse(string json, out string error) => Parse(json, ReleaseNames.Current, out error);

        /// <summary>The same for the release files of <paramref name="names"/> (Policy\ReleaseNames.cs): "file" must be its
        /// setup file (ReleaseNames.SetupFile).</summary>
        public static ReleaseInfo Parse(string json, ReleaseNames names, out string error)
        {
            names = names ?? ReleaseNames.Current;
            error = null;
            JObject o;
            try { o = JObject.Parse(json ?? ""); }
            catch (Exception) { error = "release.json is not readable"; return null; }
            var r = new ReleaseInfo
            {
                Version = Text(o, "version"),
                Channel = Text(o, "channel") ?? "beta",
                File = Text(o, "file"),
                Sha256 = (Text(o, "sha256") ?? "").ToLowerInvariant(),
                Notes = Text(o, "notes") ?? "",
                Date = Text(o, "date") ?? ""
            };
            var size = o["size"];
            if (size != null && (size.Type == JTokenType.Integer || size.Type == JTokenType.Float)) r.Size = (long)size;
            else if (size != null && size.Type == JTokenType.String && long.TryParse((string)size, out var n)) r.Size = n;

            if (string.IsNullOrWhiteSpace(r.Version) || !UpdateVersion.IsVersion(r.Version)) error = "release.json has no version";
            else if (!string.Equals(r.File, names.SetupFile, StringComparison.OrdinalIgnoreCase)) error = "release.json is not for " + names.SetupFile;
            else if (!IsSha256(r.Sha256)) error = "release.json has no SHA-256 check code";
            else if (r.Size <= 0) error = "release.json has no size";
            return error == null ? r : null;
        }

        /// <summary>64 hexadecimal characters.</summary>
        public static bool IsSha256(string s)
            => s != null && s.Length == 64 && s.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));

        private static string Text(JObject o, string name)
        {
            var t = o[name];
            if (t == null || t.Type == JTokenType.Null) return null;
            var s = t.Type == JTokenType.String ? (string)t : t.ToString();
            return s?.Trim();
        }
    }
}
