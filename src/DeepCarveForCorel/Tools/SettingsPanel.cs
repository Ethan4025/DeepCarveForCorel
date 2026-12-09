using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Running a tool by id: the tool buttons of the Panels and Lettering tabs ("run"). It has no tab of its own; the
    /// settings themselves are on the DeepCarve Settings docker (SettingsBridge).
    /// </summary>
    internal sealed class SettingsPanel : IToolPanel
    {
        public string Name => "settings";

        public object Handle(string action, JObject args)
        {
            switch (action)
            {
                case "run":
                    ToolCatalog.Run((string)args["id"], new ToolArgs { Ctrl = (bool?)args["ctrl"] ?? false, Shift = (bool?)args["shift"] ?? false });
                    return null;
                default:
                    throw new ToolStop("Unknown action " + action + ".");
            }
        }
    }
}
