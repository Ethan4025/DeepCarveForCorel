using System;

namespace DeepCarve.Corel.Connection
{
    /// <summary>
    /// One DeepCarve site: its web app (sign-in, /api/auth/session) and its API host. Production is what every part of
    /// the add-on uses. Beta is used only by the stage tabs (owner, 2026-12-09: "Production stages from: DeepCarve beta"),
    /// because production has no production Kanban yet (GET https://api.deepcarve.online/api/production/steps answered
    /// 404 "Cannot GET" that day).
    /// </summary>
    public sealed class SiteProfile
    {
        /// <summary>"deepcarve" or "beta": the value kept in stage-tabs.json.</summary>
        public string Key { get; }
        /// <summary>The site's name for messages: deepcarve.online, beta.deepcarve.online.</summary>
        public string Site { get; }
        /// <summary>The web app: https://deepcarve.online.</summary>
        public string Web { get; }
        /// <summary>The API host without a version path: https://api.deepcarve.online.</summary>
        public string ApiHost { get; }
        /// <summary>The words the pages show: "DeepCarve", "DeepCarve beta".</summary>
        public string Label { get; }

        private SiteProfile(string key, string site, string web, string apiHost, string label)
        {
            Key = key; Site = site; Web = web; ApiHost = apiHost; Label = label;
        }

        public bool IsProduction => Key == "deepcarve";

        public static readonly SiteProfile Production = new SiteProfile(
            "deepcarve", DeepCarveSession.SiteName, DeepCarveSession.WebBase,
            new Uri(DeepCarveSession.ApiBase).GetLeftPart(UriPartial.Authority), "DeepCarve");

#if DEEPCARVE_PINNED_HOSTS
        // a build pinned to deepcarve.online and api.deepcarve.online (src\Directory.Build.props, tools\check-hosts.ps1):
        // no beta site in it; "beta" is production (the stage tabs read production)
        public static readonly SiteProfile Beta = Production;
#else
        // seen 2026-12-09: the beta site's API client has the literal base "https://api-beta.deepcarve.online"
        public static readonly SiteProfile Beta = new SiteProfile(
            "beta", "beta.deepcarve.online", "https://beta.deepcarve.online", "https://api-beta.deepcarve.online", "DeepCarve beta");
#endif

        /// <summary>The profile for a kept key; anything unknown is production.</summary>
        public static SiteProfile Of(string key)
            => string.Equals((key ?? "").Trim(), "beta", StringComparison.OrdinalIgnoreCase) ? Beta : Production;

        /// <summary>
        /// Whether a cookie the browser gives for this site's web address belongs to this site itself. The browser also
        /// gives the cookies set for the whole of deepcarve.online (".deepcarve.online") when asked for
        /// beta.deepcarve.online: a beta sign-out must never delete those, and beta must not be sent production's. A
        /// cookie of the host itself ("beta.deepcarve.online" or ".beta.deepcarve.online") belongs to it. For production
        /// every cookie it is given belongs to it (as before).
        /// </summary>
        public bool OwnsCookie(string cookieDomain)
        {
            if (IsProduction) return true;
            var host = new Uri(Web).Host;
            var d = (cookieDomain ?? "").Trim().TrimStart('.');
            return string.Equals(d, host, StringComparison.OrdinalIgnoreCase);
        }
    }
}
