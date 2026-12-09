using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Library drop-down's catalog entries (ToolCatalog adds them as "library"): Import Monu-Cad (one .mcd monument
    /// or .mcc emblem at a time, <see cref="MonuCadImport.Run"/>) and the per-PC Monu-Cad fonts folder setting. The same
    /// import is the navy button of the DeepCarve Orders docker's Library tab (WebBridge "library.importMonuCad").
    /// </summary>
    internal static class LibraryTools
    {
        internal const string ImportMonuCadId = "library.import-monucad";

        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = ImportMonuCadId, Group = "Library", Section = "Import", Caption = MonuCadImport.Title,
                Tip = "Brings in one Monu-Cad file: a drawing (.mcd) as granite pieces with its lettering and art, an emblem (.mcc) as one group. Check the lettering spacing before cutting.",
                Run = MonuCadImport.Run
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = MonuCadImport.FontsKey, Group = "Library", Section = "files", Kind = "folder", Unit = "", DefaultText = "",
                Label = "Monu-Cad fonts folder",
                Help = "The Fonts folder of your own Monu-Cad (the one with Mcfonts.lst in it), for the lettering of Import Monu-Cad. " +
                       "Only read, never changed, and never copied into DeepCarve. Empty: found next to the file or in the Monu-Cad install. Set on each PC."
            };
        }
    }
}
