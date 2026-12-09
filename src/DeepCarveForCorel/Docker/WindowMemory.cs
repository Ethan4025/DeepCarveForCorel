using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Markup;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    /// <summary>
    /// What the DeepCarve window remembers on this PC only (never in a shop setup, not shown in Settings): the open tab of
    /// each view, the keep-proportions lock, the anchor, the open granite groups and the panel finish lock.
    /// </summary>
    internal static class WindowMemory
    {
        public static bool Keep
        {
            get => ToolSettings.Flag(WindowSettings.KeepKey, true);
            set => ToolSettings.RememberFlag(WindowSettings.KeepKey, value);
        }

        public static int Anchor
        {
            get { var a = (int)Math.Round(ToolSettings.Number(WindowSettings.AnchorKey, WindowUnits.DefaultAnchor)); return a >= 0 && a <= 8 ? a : WindowUnits.DefaultAnchor; }
            set => ToolSettings.RememberNumber(WindowSettings.AnchorKey, Math.Max(0, Math.Min(8, value)));
        }

        /// <summary>The panel finish lock: true = Locked (the whole panel), false = Unlocked (one section of a double outline).</summary>
        public static bool PanelLock
        {
            get => ToolSettings.Flag(WindowSettings.PanelLockKey, true);
            set => ToolSettings.RememberFlag(WindowSettings.PanelLockKey, value);
        }

        public static string Tab(string kind) => kind == null ? null : ToolSettings.Text(WindowSettings.TabKeyPrefix + kind);

        public static void SetTab(string kind, string tab)
        {
            if (kind == null || !WindowKinds.Tabs(kind).Contains(tab)) return;
            ToolSettings.RememberText(WindowSettings.TabKeyPrefix + kind, tab);
        }

        public static List<string> OpenGroups
        {
            get => (ToolSettings.Text(WindowSettings.OpenGroupsKey) ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            set => ToolSettings.RememberText(WindowSettings.OpenGroupsKey, string.Join(",", (value ?? new List<string>()).Where(v => v != null && v.Length < 60 && !v.Contains(",")).Distinct()));
        }

        /// <summary>The "remember" block of the start message.</summary>
        public static object Start() => new
        {
            tabs = WindowKinds.All.ToDictionary(k => k, Tab),
            keep = Keep,
            anchor = Anchor,
            openGroups = OpenGroups,
            panelLock = PanelLock,
        };
    }
}
