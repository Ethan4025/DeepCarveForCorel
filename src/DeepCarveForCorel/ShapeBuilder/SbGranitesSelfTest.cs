using System;
using System.Collections.Generic;
using DeepCarve.Corel.ShapeBuilder;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The looser granite name SbGranites.Resolve uses to find a picture the chosen granite lacks (SbGranites.Twin),
    /// checked without CorelDRAW (tools\check-build.ps1 runs it: 'SbGranitesSelfTest' is in its list). Reads no settings
    /// and no files.
    /// </summary>
    internal static class SbGranitesSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.Message); } }

            Try("twin", () =>
            {
                string T(string s) => SbGranites.Twin(s);
                Check(T("Georgia Grey") == T("Georgia Gray") && T("GeorgiaGray") == "georgia", "Grey is Gray: Georgia Grey finds Georgia Gray");
                Check(T("Silver Cloud Grey") == T("SIlverCloudHD") && T("Silver Cloud HD") == "silvercloud", "Silver Cloud Grey finds SIlverCloudHD");
                Check(T("Coffee Brown") == T("Coffee Brown HD") && T("Red Multi-Color") == T("RedMultiColorHD"), "a trailing HD is left out");
                Check(T("Barre Grey") == T("Barre Gray"), "Barre Grey finds Barre Gray");
                Check(T("Gray") == "gray" && T("HD") == "hd" && T("") == "" && T(null) == "", "never emptied by the rule itself");
                Check(T("China Grey Coarse HD") == "chinagraycoarse", "Grey inside a name becomes gray, not left out");
                // no collisions: different colors keep different twins
                Check(T("Barre Grey") != T("Dark Barre Grey") && T("Barre Grey") != T("Medium Barre HD"), "Barre, Dark Barre and Medium Barre stay apart");
                Check(T("Cat's Eye Brown") != T("Cat's Eye Red"), "Cat's Eye Brown and Cat's Eye Red stay apart");
                Check(T("Cloud Grey HD") != T("Dark Cloud Grey HD") && T("Cloud Grey HD") != T("Silver Cloud Grey"), "the Cloud grays stay apart");
                Check(T("Import Grey (Georgia)") != T("Import Grey (Vermont)") && T("Import Grey (Georgia)") != T("Georgia Grey"), "the Import grays stay apart");
                Check(T("Rainbow HD") != T("Rainbow UHD"), "UHD is not HD");
                // the same stone by another name (owner, 2026-12-07): Gemstone Impala Black (South African) is Impala Black HD
                Check(T("Impala Black (South African)") == T("Impala Black HD") && T("ImpalaBlack(SouthAfrican)") == "impalablack", "Impala Black (South African) finds Impala Black HD");
                Check(T("Indian Impala") != T("Impala Black HD") && T("Dark Impala Flash HD") != T("Impala Black HD"), "Indian Impala and Dark Impala Flash stay apart from Impala Black");
                var names = new[] { "African Red", "American Black", "Aurora Red", "Bahama Blue", "Barre Grey", "Blue Pearl", "Canadian Mahogany", "Carnelian",
                    "Cat's Eye Brown", "Chapel Rose", "Coffee Brown", "Colonial Rose", "Coral Green", "Coral Pink", "Dark Barre Grey", "Emerald Pearl", "Flash Black",
                    "Galaxy Black", "Georgia Grey", "Impala Black (South African)", "Import Grey (Georgia)", "Import Grey (Vermont)", "Indian Mahogany", "India Red",
                    "Jet Black", "Kershaw Pink", "Mahogany", "Marina Blue", "Missouri Red", "Moonlight Grey", "North American Pink", "Ocean Green", "Paradiso",
                    "Pink Pearl", "Red Multi-Color", "Salisbury Pink", "Silver Cloud Grey", "Steel Gray", "Sunset Red", "Tan Brown", "Tropical Green", "Vega Blue",
                    "Woodland", "Zimbabwe Black" };
                var seen = new Dictionary<string, string>();
                foreach (var n in names)
                {
                    var t = T(n);
                    if (seen.TryGetValue(t, out var was)) fails.Add("Gemstone colors " + was + " and " + n + " share the twin " + t);
                    else seen[t] = n;
                }
            });

            return fails;
        }
    }
}
