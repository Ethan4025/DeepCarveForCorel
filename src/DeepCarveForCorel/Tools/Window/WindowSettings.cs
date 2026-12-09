using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The DeepCarve window's settings, shown on the Settings docker (ToolCatalog lists them through WindowTools.Settings):
    /// page presets and the letter limits per role (none by default). Contour
    /// Keep the original is remembered on this PC (lines.contour-keep). The window's own places (tab per view, anchor, keep
    /// proportions, open granite groups, finish lock) are remembered on this PC only and are not settings.
    /// </summary>
    internal static class WindowSettings
    {
        public const string PresetsKey = "window.page-presets";

        // remembered on this PC (ToolSettings.Remember*), never in a shop setup
        public const string KeepKey = "window.keep";
        public const string AnchorKey = "window.anchor";
        public const string TabKeyPrefix = "window.tab.";
        public const string OpenGroupsKey = "window.open-groups";
        public const string PanelLockKey = "window.panel-lock";
        // the floating DeepCarve window (Docker\WindowFloat.cs, 2026-12-07): its place and size ("x,y,width,height" in
        // screen pixels) and whether it was open when CorelDRAW last closed
        public const string PlaceKey = "window.place";
        public const string OpenKey = "window.open";

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = PresetsKey, Group = "Plot", Label = "DeepCarve window page sizes", Unit = "", Kind = "text",
                DefaultText = string.Join("; ", WindowUnits.DefaultPresets),
                Help = "The page sizes the DeepCarve window lists when nothing is selected, separated by semicolons, for example \"Shop proof 11 x 8.5 in; Letter 8.5 x 11 in\". Fit page to artwork sizes the page to the drawing."
            };
            string[] labels = { "Letter limit: family name", "Letter limit: names and dates", "Letter limit: epitaph" };
            for (int i = 0; i < WindowCounts.LimitKeys.Length; i++)
            {
                yield return new SettingDef
                {
                    Key = WindowCounts.LimitKeys[i], Group = "Lettering", Label = labels[i], Unit = "letters", Default = 0, Min = 0, Max = 2000,
                    Help = "The DeepCarve window counts the letters for each lettering role and shows \"Over by\" in orange-yellow above this many. 0 means no limit (only the count shows)."
                };
            }
            // Contour's "Keep the original" (lines.contour-keep) is remembered on this PC like Contour's other choices
            // (lines.contour-last, -holes, -corner), not a shop setting: a shop value would win over the window's check box.
        }

        /// <summary>The page-size rows: the setting split on semicolons and new lines, or the starting list.</summary>
        public static List<string> PresetRows(string saved)
        {
            if (string.IsNullOrWhiteSpace(saved)) return WindowUnits.DefaultPresets.ToList();
            return saved.Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.Trim()).Where(r => r.Length > 0).ToList();
        }
    }
}
