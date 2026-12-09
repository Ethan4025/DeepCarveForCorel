using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The "panels" panel of the DeepCarve Tools docker (ui\tools\panels.js): the Standard panels settings and
    /// Build button, and the exact spacing controls. Every value arrives in inches (the page converts mm).
    /// </summary>
    internal sealed class PanelsPanel : IToolPanel
    {
        public string Name => "panels";

        public object Handle(string action, JObject args)
        {
            switch (action)
            {
                case "load":
                    return new
                    {
                        options = PanelsOptions.Saved(),
                        across = new { gap = ToolSettings.Number(PanelsSpacing.AcrossKey), mode = PanelsSpacing.Mode(true) },
                        down = new { gap = ToolSettings.Number(PanelsSpacing.DownKey), mode = PanelsSpacing.Mode(false) }
                    };
                case "save":
                    {
                        var o = Options(args);
                        o.Save();
                        return new { note = "Saved. Build panel on the toolbar now uses these settings." };
                    }
                case "units":
                    {
                        // Panels is inches only (owner Q12, 2026-12-07): the tab no longer sends this; an older page's
                        // unit choice is taken and ignored, nothing is saved
                        return null;
                    }
                case "build":
                    {
                        // the DeepCarve window's Edit Panel sends undoName (WindowBridge); the Tools docker keeps Build panel
                        var name = (string)args["undoName"];
                        var note = PanelsBuilder.Build(Options(args), name == "Edit Panel" ? name : "Build panel");
                        return new { note = note == null ? "Panel built. Edit > Undo (Ctrl+Z) takes it back in one step." : note == "" ? "Nothing was changed." : note };
                    }
                case "space":
                    {
                        bool across = (string)args["dir"] == "across";
                        double gap = Gap(args);
                        var mode = (string)args["mode"] ?? "objects";
                        PanelsSpacing.SetMode(across, mode);
                        ToolSettings.RememberNumber(across ? PanelsSpacing.AcrossKey : PanelsSpacing.DownKey, gap);   // this PC only
                        PanelsSpacing.Space(across, mode, gap);
                        return new { note = across ? "Spaced across." : "Spaced down." };
                    }
                case "spread":
                    return new { note = PanelsSpacing.Spread() };
                case "split":
                    {
                        int n = PanelsTools.SplitLines();
                        return new { note = "Split into " + n + (n == 1 ? " line." : " lines.") };
                    }
                default:
                    throw new ToolStop("Unknown action " + action + ".");
            }
        }

        private static PanelsOptions Options(JObject args)
        {
            var o = (args["options"] as JObject)?.ToObject<PanelsOptions>();
            if (o == null) throw new ToolStop("The panel settings did not arrive. Close and reopen the panel.");
            o.Check();
            return o;
        }

        private static double Gap(JObject args)
        {
            var t = args["gap"];
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) throw new ToolStop("Type a gap first.");
            double v = (double)t;
            if (v < 0 || v > 100) throw new ToolStop("The gap must be between 0 and 100 inches.");
            return v;
        }
    }
}
