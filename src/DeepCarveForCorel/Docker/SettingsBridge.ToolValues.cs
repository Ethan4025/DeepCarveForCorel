using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    // SettingsBridge (see SettingsBridge.cs): tool values from the DeepCarve Tools tabs shown in Settings (quick letter sizes, measured letter, Panels spacing).
    internal static partial class SettingsBridge
    {
        // ---------------------------------------------------------------- tool values brought into Settings
        // Values the DeepCarve Tools docker's tabs keep (this PC), shown in Settings too with the same key and effect:
        // the quick cap-height sizes and the measured letter (Lettering tab), and how Horizontal / Vertical spacing measure
        // (Panels tab). Changing them here is the same as changing them on those tabs.

        private const string SizesKey = "text.sizes", KeyCharKey = "text.key-char";
        private static readonly double[] StartSizes = { 0.5, 0.75, 1, 1.25, 1.5 };
        private static readonly (string Id, string Name)[] AcrossNames = { ("objects", "Objects"), ("left", "Left edges"), ("centers", "Centers"), ("right", "Right edges") };
        private static readonly (string Id, string Name)[] DownNames =
            { ("objects", "Objects"), ("top", "Top edges"), ("centers", "Centers"), ("bottom", "Bottom edges"), ("text-top", "Text top"), ("text-bottom", "Text bottom") };

        private static string ModeKey(bool across) => (across ? PanelsSpacing.AcrossKey : PanelsSpacing.DownKey) + ".mode";

        private static bool IsToolValue(string key) =>
            key == SizesKey || key == KeyCharKey || key == ModeKey(true) || key == ModeKey(false);

        private static IEnumerable<Dictionary<string, object>> ToolValues()
        {
            var sizes = TextGeometry.Sizes();
            var s = Item(SizesKey, "Lettering", "Quick letter sizes",
                "The sizes listed for Letter Size on the Lettering tab of DeepCarve Tools, one per line, in inches.",
                "list", sizes.Select(v => ToolDialogs.Num(v)).ToList(), StartSizes.Select(v => ToolDialogs.Num(v)).ToList());
            s["unit"] = "in";
            s["isDefault"] = sizes.SequenceEqual(StartSizes);
            yield return s;
            var k = Item(KeyCharKey, "Lettering", "Letter measured for Letter Size",
                "Letter Size makes this letter (its capital height) the height asked for. Usually H.", "text", TextGeometry.KeyChar(), "H");
            k["defaultText"] = "H";
            k["maxLength"] = 1;
            yield return k;
            foreach (var across in new[] { true, false })
            {
                var names = across ? AcrossNames : DownNames;
                var now = PanelsSpacing.Mode(across);
                var m = Item(ModeKey(across), "Panels", across ? "Horizontal: measure from" : "Vertical: measure from",
                    across ? "Where the gap of Horizontal spacing is measured from. The Panels tab of DeepCarve Tools shows the same choice."
                           : "Where the gap of Vertical spacing is measured from. Text top and Text bottom measure lettering by cap height and baseline.",
                    "choice", names.First(n => n.Id == now).Name, names[0].Name);
                m["options"] = names.Select(n => n.Name).ToList();
                m["defaultText"] = names[0].Name;
                yield return m;
            }
        }

        private static object SetToolValue(string key, JToken v)
        {
            if (key == SizesKey)
            {
                var parts = v is JArray a ? a.Select(x => x?.ToString() ?? "").ToList()
                          : ((string)v ?? "").Split(new[] { '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                var list = new List<double>();
                // the one rule for typed sizes (LengthText, owner Q4 / B36): inches, whole numbers and decimals only
                foreach (var p in parts.Select(x => x.Trim()).Where(x => x.Length > 0))
                {
                    var n = Tools.LengthText.Parse(p);
                    if (n == null) throw new ToolStop("Quick letter sizes: \"" + p + "\" is not a size. " + Tools.LengthText.Refusal);
                    if (n <= 0 || n >= 1000) throw new ToolStop("Quick letter sizes: each size must be more than 0 and less than 1000.");
                    list.Add(n.Value);
                }
                if (list.Count == 0) { ToolSettings.Put(SizesKey, null); }
                else TextGeometry.SetSizes(list);
                var now = TextGeometry.Sizes();
                return new { key, value = (object)now.Select(x => ToolDialogs.Num(x)).ToList(), isDefault = now.SequenceEqual(StartSizes) };
            }
            if (key == KeyCharKey)
            {
                var t = v == null || v.Type == JTokenType.Null ? "" : ((string)v ?? "").Trim();
                if (t.Length == 0) ToolSettings.SetText(KeyCharKey, null);
                else TextGeometry.SetKeyChar(t);              // one letter, else a plain message
                return new { key, value = (object)TextGeometry.KeyChar() };
            }
            bool across = key == ModeKey(true);
            var names = across ? AcrossNames : DownNames;
            var text = v == null || v.Type == JTokenType.Null ? names[0].Name : ((string)v ?? "").Trim();
            var pick = names.FirstOrDefault(n => string.Equals(n.Name, text, StringComparison.OrdinalIgnoreCase) || n.Id == text);
            if (pick.Id == null) throw new ToolStop((across ? "Horizontal" : "Vertical") + ": choose one of " + string.Join(", ", names.Select(n => n.Name)) + ".");
            PanelsSpacing.SetMode(across, pick.Id);
            return new { key, value = (object)pick.Name };
        }

        private static object ResetToolValue(string key)
        {
            if (key == SizesKey) { ToolSettings.Put(SizesKey, null); return new { key, value = (object)StartSizes.Select(x => ToolDialogs.Num(x)).ToList(), isDefault = true }; }
            if (key == KeyCharKey) { ToolSettings.SetText(KeyCharKey, null); return new { key, value = (object)"H" }; }
            ToolSettings.RememberText(key, null);              // this PC only, as the Panels tab saves it
            return new { key, value = (object)(key == ModeKey(true) ? AcrossNames : DownNames)[0].Name };
        }
    }
}
