using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// A panel of the DeepCarve Tools docker (ui\tools.html): its page script (ui\tools\&lt;name&gt;.js) calls
    /// <see cref="Handle"/> with an action and arguments, on CorelDRAW's thread. Throw <see cref="ToolStop"/>
    /// for a message to the user. Push news to the page with <see cref="ToolsDocker.Push"/>.
    /// </summary>
    public interface IToolPanel
    {
        /// <summary>"fills", "panels", "lettering", "plot" or "settings" (no tab of its own: the tool buttons of
        /// the Panels and Lettering tabs run tools through it).</summary>
        string Name { get; }
        /// <summary>Returns something JSON can carry (an anonymous object, a list, a string, null).</summary>
        object Handle(string action, JObject args);
    }
}
