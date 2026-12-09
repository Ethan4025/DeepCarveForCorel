using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>The panels of the DeepCarve Tools docker, each from its own group's folder.</summary>
    internal static class ToolPanels
    {
        private static List<IToolPanel> _all;
        public static IReadOnlyList<IToolPanel> All
        {
            get
            {
                if (_all != null) return _all;
                var list = new List<IToolPanel>();
                void Add(Func<IToolPanel> make) { try { list.Add(make()); } catch (Exception ex) { Log.Write("tools: a panel did not start: " + ex.Message); } }
                Add(() => new FillsPanel());
                Add(() => new PanelsPanel());
                Add(() => new LetteringPanel());
                Add(() => new PlotPanel());
                Add(() => new SettingsPanel());
                return _all = list;
            }
        }
        /// <summary>A panel by name (also used by the Settings docker's bridge and the Shape Builder docker).</summary>
        public static IToolPanel Find(string name) => All.FirstOrDefault(p => p.Name == name);
    }
}
