using System;

namespace DeepCarve.Corel.Updates
{
    /// <summary>
    /// The names a release carries in the releases repo, per edition (docs\Trial-Merge.md, docs\Updates.md), from ONE
    /// commit (tools\publish-release.ps1 -Edition):
    ///   Full   tag v&lt;version&gt;        DeepCarveSetup.exe        release.json        (unchanged)
    ///   Trial  tag trial-v&lt;version&gt;  DeepCarveSetup-Trial.exe  release-trial.json
    /// A Full build never takes a trial release (its tag does not start with "v", its files have other names) and a Trial
    /// build takes only trial releases. The one exception is deliberate: a Trial install whose deepcarve.online sign-in is
    /// confirmed moves to Full (src\Licensing\RestoreFlow.cs; since 2026-12-12 through deepcarve.design, no key). In the policy folder because it
    /// is the only edition-dependent part of the update code; linked into setup and DeepCarveLicense.dll with it.
    /// </summary>
    internal sealed class ReleaseNames
    {
        public string Edition { get; }
        public string TagPrefix { get; }
        public string SetupFile { get; }
        public string InfoFile { get; }

        private ReleaseNames(string edition, string tagPrefix, string setupFile, string infoFile)
        {
            Edition = edition; TagPrefix = tagPrefix; SetupFile = setupFile; InfoFile = infoFile;
        }

        public static readonly ReleaseNames Full = new ReleaseNames("Full", "v", "DeepCarveSetup.exe", "release.json");
        public static readonly ReleaseNames Trial = new ReleaseNames("Trial", "trial-v", "DeepCarveSetup-Trial.exe", "release-trial.json");

        /// <summary>The names this build takes (src\Directory.Build.props, DeepCarveEdition).</summary>
#if DEEPCARVE_TRIAL
        public static ReleaseNames Current => Trial;
#else
        public static ReleaseNames Current => Full;
#endif

        /// <summary>True for a tag of this edition: the prefix, then a version ("v0.1.12"; "trial-v0.1.12").</summary>
        public bool IsTag(string tag)
        {
            tag = (tag ?? "").Trim();
            if (!tag.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase)) return false;
            var rest = tag.Substring(TagPrefix.Length);
            return rest.Length > 0 && char.IsDigit(rest[0]) && UpdateVersion.IsVersion(rest);
        }

        /// <summary>"trial-v0.1.12" -> "0.1.12" (a tag of this edition; anything else as UpdateVersion.Clean has it).</summary>
        public string VersionOf(string tag)
        {
            tag = (tag ?? "").Trim();
            return IsTag(tag) ? UpdateVersion.Clean(tag.Substring(TagPrefix.Length)) : UpdateVersion.Clean(tag);
        }
    }
}
