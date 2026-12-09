using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    // SettingsBridge (see SettingsBridge.cs): the granite library options.
    internal static partial class SettingsBridge
    {
        // ---------------------------------------------------------------- granite library

        /// <summary>granite.libraries: { count, switches: { key: on }, folders: [{ label, path, readOnly, count, found }] } (reload: read the folders again).</summary>
        public static object Granite(bool reload)
        {
            var st = JObject.FromObject(FillsPanel().Handle(reload ? "reload" : "state", new JObject()));
            var granites = st["granites"] as JArray;
            var switches = st["switches"] as JObject;
            return new
            {
                count = granites?.Count ?? 0,
                switches = switches == null ? new List<object>() : switches.Properties().Select(p => (object)new { key = p.Name, on = (bool?)p.Value ?? true }).ToList(),
                folders = st["folders"]
            };
        }

        /// <summary>granite.switch: { key, on }</summary>
        public static object GraniteSwitch(JObject payload)
        {
            SubscriptionLock.Require();
            FillsPanel().Handle("switch", new JObject { ["key"] = payload["key"], ["on"] = payload["on"] });
            return new { key = (string)payload["key"], on = (bool?)payload["on"] ?? true };
        }

        /// <summary>granite.newGranite: the Add a granite tool (asks for its pictures in CorelDRAW).</summary>
        public static object NewGranite()
        {
            SubscriptionLock.Require();
            FillsPanel().Handle("new-granite", new JObject());
            return new { ok = true };
        }

        private static IToolPanel FillsPanel() => ToolPanels.Find("fills") ?? throw new ToolStop("The granite library is not available.");
    }
}
