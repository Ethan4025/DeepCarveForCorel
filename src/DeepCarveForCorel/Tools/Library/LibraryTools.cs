using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Library drop-down's catalog entries (ToolCatalog adds them as "library"): the shop library (owner, 2026-12-09:
    /// Place from library, Save as template, Save as emblem, Replace emblem, Resize template; <see cref="LibraryPlace"/>,
    /// <see cref="LibrarySave"/>, <see cref="LibraryReplace"/>, <see cref="LibraryResize"/>),
    /// Import Monu-Cad (one .mcd monument or .mcc emblem at a time, <see cref="MonuCadImport.Run"/>), and the per-PC
    /// settings: the shop library folder and the Monu-Cad fonts folder. The import is also the navy button of the
    /// DeepCarve Orders docker's Library tab (WebBridge "library.importMonuCad").
    /// </summary>
    internal static class LibraryTools
    {
        internal const string ImportMonuCadId = "library.import-monucad";
        internal const string ImportFlexiId = "library.import-flexi";
        internal const string PlaceId = "library.place", SaveTemplateId = "library.save-template", SaveEmblemId = "library.save-emblem";
        internal const string ReplaceEmblemId = "library.replace-emblem", ResizeId = "library.resize-template";

        // ------------------------------------------------------------------ run from the Library tab (round 3)

        /// <summary>
        /// The words of the last library tool run from the Library tab (<see cref="ToolArgs.Values"/> given): the note a
        /// drop-down run shows in a box. Null when it was cancelled. Set and read on CorelDRAW's thread only.
        /// </summary>
        internal static string LastNote;

        /// <summary>A question the Library tab asks before trying again (Save over a design already there), else null.</summary>
        internal static string LastAsk;

        /// <summary>Clears <see cref="LastNote"/> and <see cref="LastAsk"/> before a run from the Library tab.</summary>
        internal static void ClearLast() { LastNote = null; LastAsk = null; }

        /// <summary>True when the Library tab started the tool with its own values (no form is shown then).</summary>
        internal static bool FromPage(ToolArgs a) => a?.Values != null;

        internal static string Text(ToolArgs a, string key) =>
            a?.Values != null && a.Values.TryGetValue(key, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;

        internal static double? Number(ToolArgs a, string key)
        {
            if (a?.Values == null || !a.Values.TryGetValue(key, out var v) || v == null) return null;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return null; }
        }

        internal static bool Flag(ToolArgs a, string key) =>
            a?.Values != null && a.Values.TryGetValue(key, out var v) && v is bool b && b;

        /// <summary>The tool's closing note: in a box from the drop-down, kept for the Library tab otherwise.</summary>
        internal static void Done(ToolArgs a, string title, string note)
        {
            if (FromPage(a)) LastNote = note;
            else ToolDialogs.Info(title, note);
        }

        internal static IEnumerable<ToolDef> Tools()
        {
            // the shop library (owner, 2026-12-09): monument templates and emblems in their own folder
            yield return new ToolDef
            {
                Id = PlaceId, Group = "Library", Section = "Library", Caption = LibraryPlace.Title,
                Tip = "Brings a monument template or an emblem from the shop library onto the page, centered and selected. The granite is gray until you pick one.",
                Run = LibraryPlace.Run
            };
            yield return new ToolDef
            {
                Id = SaveTemplateId, Group = "Library", Section = "Library", Caption = LibrarySave.TemplateTitle,
                Tip = "Saves the selected stone (its pieces, lettering and art) as a monument template in the shop library. Your drawing is not changed. DeepCarve admins only.",
                Run = LibrarySave.Template
            };
            yield return new ToolDef
            {
                Id = SaveEmblemId, Group = "Library", Section = "Library", Caption = LibrarySave.EmblemTitle,
                Tip = "Saves the selection as an emblem in the shop library. Emblems from Monu-Cad are marked Shop only and never synced. DeepCarve admins only.",
                Run = LibrarySave.Emblem
            };
            // owner, 2026-12-09: on a smaller template emblems keep their size, on a larger one they grow
            yield return new ToolDef
            {
                Id = ReplaceEmblemId, Group = "Library", Section = "Library", Caption = LibraryReplace.Title,
                Tip = "Swaps the selected emblem for one from the shop library, at the same spot and the same height. Ctrl+Z puts the old one back.",
                Run = LibraryReplace.Run
            };
            yield return new ToolDef
            {
                Id = ResizeId, Group = "Library", Section = "Library", Caption = LibraryResize.Title,
                Tip = "Gives a placed template a new size: type the width and height of the main piece. Lettering and panels keep their size; emblems keep their size on a smaller stone and grow on a larger one.",
                Run = LibraryResize.Run
            };
            yield return new ToolDef
            {
                Id = ImportMonuCadId, Group = "Library", Section = "Import", Caption = MonuCadImport.Title,
                Tip = "Brings in one Monu-Cad file: a drawing (.mcd) as granite pieces with its lettering and art, an emblem (.mcc) as one group. Check the lettering spacing before cutting.",
                Run = MonuCadImport.Run
            };
            // owner, 2026-12-12: Import Flexi next to Import Monu-Cad
            yield return new ToolDef
            {
                Id = ImportFlexiId, Group = "Library", Section = "Import", Caption = FlexiImport.Title,
                Tip = "Brings in one Flexi file: a FlexiSIGN document (.fs), or an .eps, .plt or .scv export, true size as one shape of cutting outlines. Live text with no outlines in the file is left out.",
                Run = FlexiImport.Run
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = LibraryStore.FolderKey, Group = "Library", Section = "files", Kind = "folder", Unit = "", DefaultText = "",
                Label = "Shop library folder",
                Help = "Where your monument templates and emblems are kept. Use a shared network folder so every PC sees the same library. Set on each PC."
            };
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
