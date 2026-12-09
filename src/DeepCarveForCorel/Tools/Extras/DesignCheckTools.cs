using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Design checks, sizes and revisions: the "Check layout" tool (Arrange > Check) and the settings of the layout
    /// check, the proof info bar's sizes and letter counts, and the many-revisions flag of the Design time card.
    /// Listed by ToolCatalog ("design-checks").
    /// </summary>
    internal static class DesignCheckTools
    {
        internal static IEnumerable<ToolDef> Tools() => LayoutCheck.Tools();

        internal static IEnumerable<SettingDef> Settings()
        {
            foreach (var s in LayoutCheck.Settings()) yield return s;
            yield return new SettingDef
            {
                Key = Proofs.ProofInfoBar.SizesKey, Group = "Proofs", Label = "Info bar: sizes measured from the drawing", Unit = "on/off", Default = 1, Min = 0, Max = 1,
                Help = "On: the granite table shows each piece's size measured from the drawing (width × thickness × height in inches) and the overall rise of stacked pieces. Off: the sizes from the order are shown."
            };
            yield return new SettingDef
            {
                Key = Proofs.ProofInfoBar.CharsKey, Group = "Proofs", Label = "Info bar: letter count per piece", Unit = "on/off", Default = 0, Min = 0, Max = 1,
                Help = "Adds how many letters are on each piece to the info bar (counted the way the Lettering settings say)."
            };
            foreach (var s in Proofs.ProofInfoBarSettings.Settings()) yield return s;
            yield return new SettingDef
            {
                Key = Orders.ProofRevisions.ManyKey, Group = "Time tracker", Label = "Flag orders with this many revisions", Unit = "", Default = 4, Min = 1, Max = 50,
                Help = "The Design time card flags an order once this many revised proofs have been saved after the first one. Default 4."
            };
        }
    }
}
