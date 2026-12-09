using System;
using System.Reflection;

namespace DeepCarve.Corel.Updates
{
    /// <summary>DeepCarve's version numbers (0.1.N during the beta, owner, 2026-12-09): this add-on's own, and comparing two.</summary>
    internal static class UpdateVersion
    {
        /// <summary>
        /// Compares two versions part by part ("0.1.10" is newer than "0.1.9"). A leading "v" is ignored, so is anything
        /// after "+" or "-" ("0.1.2+abc" is "0.1.2"), and a missing part counts as 0 ("0.1" is "0.1.0"). Negative when
        /// <paramref name="a"/> is older, 0 when the same, positive when newer. A part that is not a number counts as 0.
        /// </summary>
        public static int Compare(string a, string b)
        {
            var x = Parts(a);
            var y = Parts(b);
            int n = Math.Max(x.Length, y.Length);
            for (int i = 0; i < n; i++)
            {
                long p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
                if (p != q) return p < q ? -1 : 1;
            }
            return 0;
        }

        /// <summary>True for "0.1.2", "v0.1.2" or "0.1.2+abc": digits and dots, at least one number.</summary>
        public static bool IsVersion(string s)
        {
            var core = Core(s);
            if (core.Length == 0) return false;
            foreach (var part in core.Split('.'))
            {
                if (part.Length == 0) return false;
                foreach (var c in part) if (c < '0' || c > '9') return false;
            }
            return true;
        }

        /// <summary>"v0.1.2+abc" -> "0.1.2".</summary>
        public static string Clean(string s) => Core(s);

        private static string Core(string s)
        {
            s = (s ?? "").Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int cut = s.IndexOfAny(new[] { '+', '-' });
            if (cut >= 0) s = s.Substring(0, cut);
            return s.Trim();
        }

        private static long[] Parts(string s)
        {
            var core = Core(s);
            if (core.Length == 0) return new long[0];
            var parts = core.Split('.');
            var r = new long[parts.Length];
            for (int i = 0; i < parts.Length; i++) long.TryParse(parts[i], out r[i]);
            return r;
        }

        /// <summary>
        /// This add-on's version ("0.1.0"), from DeepCarve.dll (src\Directory.Build.props): the informational version
        /// without the "+commit" part, or the assembly version. "unknown" when neither can be read.
        /// (Was DeepCarveMenu.About's own code until 2026-12-09.)
        /// </summary>
        public static string Current()
        {
            var asm = typeof(UpdateVersion).Assembly;
            string version = null;
            try { version = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion; } catch { }
            if (string.IsNullOrEmpty(version)) version = asm.GetName().Version?.ToString(3) ?? "unknown";
            var plus = version.IndexOf('+');                     // "0.1.0+abc123" -> "0.1.0"
            if (plus > 0) version = version.Substring(0, plus);
            return version;
        }
    }
}
