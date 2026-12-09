using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The DeepCarve window's catalog entries (ToolCatalog adds them as "window"): its settings, and the hidden tool
    /// "dev.window-tests" (no group, never on a menu). The developer starts the checks from Settings > Shop > CorelDRAW >
    /// DeepCarve window checks, which calls WindowLiveTest.Run directly.
    /// </summary>
    internal static class WindowTools
    {
        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "dev.window-tests", Group = null, Caption = "DeepCarve window checks",
                Tip = "Builds sample shapes in a new scratch drawing, checks what the DeepCarve window shows and changes, writes PASS/FAIL lines to the DeepCarve log, and closes the drawing without saving.",
                Run = a => WindowLiveTest.Run()
            };
        }

        internal static IEnumerable<SettingDef> Settings() => WindowSettings.Settings();
    }
}
