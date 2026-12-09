using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel
{
    /// <summary>The Fit panel margins for a panel's kind (Settings, shop-wide): family margins are times the letter height.</summary>
    internal static class WindowPanelMargins
    {
        public static (string Ends, string Top, string Unit) Keys(string kind)
        {
            if (kind == PanelUnit.Family) return (PanelsFit.FamilySideKey, PanelsFit.FamilyTopKey, "xLetter");
            if (kind == PanelUnit.Epitaph) return (PanelsFit.EpitaphSideKey, PanelsFit.EpitaphTopKey, "in");
            return (PanelsFit.SideKey, PanelsFit.TopKey, "in");
        }

        public static object Read(string kind)
        {
            var k = Keys(kind);
            return new
            {
                ends = WindowUnits.Json(ToolSettings.Number(k.Ends, ToolCatalog.Setting(k.Ends)?.Default ?? 1)),
                topBottom = WindowUnits.Json(ToolSettings.Number(k.Top, ToolCatalog.Setting(k.Top)?.Default ?? 0.5)),
                unit = k.Unit,
            };
        }
    }
}
