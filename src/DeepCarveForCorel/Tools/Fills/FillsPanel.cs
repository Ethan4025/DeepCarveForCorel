using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Granite and the Finishes &amp; colors tabs of the DeepCarve Tools docker. Granite (ui\tools\fills.js): the
    /// granite to apply, favourites, the granite library (in open/close sections by color, and the shop's own color groups, see
    /// FillsColors), the grayscale buttons and the granite settings. Finishes &amp;
    /// colors (ui\tools\finishes.js, split off 2026-12-05; it calls this same panel, "fills"): the finish picker, the
    /// Paint colors and the other finish and paint tools ("colors" gives that tab what it shows).
    /// </summary>
    internal sealed class FillsPanel : IToolPanel
    {
        private const string FavoritesKey = "fills.favorites";
        private const string ThumbKey = "fills.thumb";
        private const string OpenColorsKey = "fills.open-colors";

        public string Name => "fills";

        public object Handle(string action, JObject args)
        {
            switch (action)
            {
                case "state": return State(false);
                case "reload": return State(true);
                case "colors": return Colors();
                case "tool":
                    {
                        // a few buttons of the two tabs run these drop-down tools (only these)
                        var id = (string)args["id"];
                        if (!TabTools.Contains(id)) throw new ToolStop("Unknown tool.");
                        ToolCatalog.Run(id, new ToolArgs());
                        return null;
                    }
                case "apply":
                    return new { note = FillsActions.Apply((string)args["key"], out _), last = ToolSettings.Text(FillsActions.LastKey), finishes = Finishes() };
                case "finish":
                    {
                        var f = FillsFinish.Parse((string)args["finish"]);
                        if (f == null || !FillsFinish.Picker.Contains(f.Value)) throw new ToolStop("Unknown finish.");
                        return new { note = FillsActions.SetFinish(f.Value, out _) };
                    }
                case "color":
                    {
                        // "Color group…" on a tile: the shop's color group for one granite (null or "auto" = worked out again)
                        var g = FillsLibrary.Find((string)args["key"]);
                        var c = (string)args["color"];
                        var pick = FillsColors.Set(g, string.IsNullOrEmpty(c) ? null : c);
                        return new { key = g.Key, color = pick.Color, colorBy = pick.By, colorAuto = pick.Auto,
                                     note = g.Name + (pick.By == "shop" ? " is in " + FillsColors.Label(pick.Color) + " now." : " is back in " + FillsColors.Label(pick.Color) + " (worked out).") };
                    }
                case "group-new":
                    {
                        // "New color group…" at the bottom of a granite's Color group list: the group, and the granite moves into it
                        var key = (string)args["key"];
                        var g = string.IsNullOrEmpty(key) ? null : FillsLibrary.Find(key) ?? throw new ToolStop("That granite is not in the library any more. Reload the library.");
                        var grp = FillsColors.AddGroup((string)args["name"], (string)args["dot"], g);
                        return new { group = new { id = grp.Id, label = grp.Label, dot = grp.Dot, custom = true },
                                     note = g != null ? g.Name + " is in " + grp.Label + " now." : grp.Label + " made." };
                    }
                case "group-edit":
                    {
                        // "Rename or remove groups…": a new name and/or dot color for one of the shop's color groups
                        var grp = FillsColors.EditGroup((string)args["id"], (string)args["name"], (string)args["dot"]);
                        return new { group = new { id = grp.Id, label = grp.Label, dot = grp.Dot, custom = true }, note = grp.Label + " saved." };
                    }
                case "group-remove":
                    {
                        // its granites go back to the color worked out for them
                        var label = FillsColors.Label((string)args["id"]);
                        int n = FillsColors.RemoveGroup((string)args["id"]);
                        return new { note = label + " removed." + (n == 0 ? "" : n == 1 ? " Its granite is back in its worked-out color." : " Its " + n + " granites are back in their worked-out colors.") };
                    }
                case "open-colors":
                    {
                        // which color sections of the library are open, remembered on this PC (built-in colors and the shop's groups)
                        // when the shop's file can't be read just now (being saved on another PC), keep the ids that look like
                        // the shop's groups instead of forgetting them
                        bool read = FillsColors.TryCustom(out var custom);
                        var known = new HashSet<string>(FillsColors.Families.Select(f => f.Id).Concat(custom.Select(c => c.Id)));
                        var ids = (args["ids"] as JArray)?.Select(k => (string)k)
                            .Where(k => k != null && (known.Contains(k) || (!read && System.Text.RegularExpressions.Regex.IsMatch(k, "^g[0-9a-f]{8}$"))))
                            .Distinct().ToList() ?? new List<string>();
                        ToolSettings.RememberText(OpenColorsKey, string.Join(",", ids));
                        return null;
                    }
                case "favorite": return SetFavorite((string)args["key"], (bool?)args["on"] ?? true);
                case "order": return Order((args["keys"] as JArray)?.Select(k => (string)k).Where(k => k != null).ToList() ?? new List<string>());
                case "thumb":
                    ToolSettings.SetNumber(ThumbKey, Math.Max(24, Math.Min(130, (double?)args["px"] ?? 64)));
                    return null;
                case "paint":
                    {
                        var paint = FillsPaints.Find((string)args["name"]) ?? throw new ToolStop("Unknown paint color.");
                        return new { note = FillsPaints.PaintSelection(paint, out _), paintLast = paint.Name };
                    }
                case "unpaint": return new { note = FillsPaints.RemoveFromSelection() };
                case "which": return new { note = FillsActions.Which() };
                case "grey": return new { note = FillsActions.ToGray() };
                case "restore": return new { note = FillsActions.Restore(out _) };
                case "forget": return new { note = FillsActions.Forget() };
                case "switch":
                    {
                        var key = (string)args["key"];
                        if (!FillsActions.Switches.Contains(key)) throw new ToolStop("Unknown setting.");
                        ToolSettings.SetFlag(key, (bool?)args["on"] ?? true);
                        return null;
                    }
                case "new-granite":
                    FillsNewGranite.Run();
                    return null;
                default:
                    throw new ToolStop("Unknown action " + action + ".");
            }
        }

        private object State(bool fresh)
        {
            var all = FillsLibrary.All(fresh);
            var textures = FillsLibrary.TexturesRoot;
            bool texturesFound = FillsLibrary.TexturesFound;
            var own = FillsLibrary.OwnRoot;
            if (fresh) FillsColors.Reset();
            var colors = FillsColors.For(all, out var custom);   // one read of the shop's file for both
            var open = ToolSettings.Text(OpenColorsKey);
            return new
            {
                granites = all.Select(g => new
                {
                    key = g.Key, name = g.Name, size = g.Size, tags = g.Tags, own = g.Own, thumb = g.Thumb, missing = g.Missing().ToList(),
                    color = colors[g.Key].Color, colorBy = colors[g.Key].By, colorAuto = colors[g.Key].Auto
                }),
                // the library's color sections in order (the built-in colors, then the shop's own groups in the order made),
                // and which are open on this PC (null: never chosen yet)
                colors = FillsColors.Families.Select(c => new { id = c.Id, label = c.Label, dot = (string)null, custom = false })
                    .Concat(custom.Select(c => new { id = c.Id, label = c.Label, dot = c.Dot, custom = true })).ToList(),
                maxGroupName = FillsColors.MaxName,
                openColors = open == null ? null : open.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList(),
                favorites = Favorites(),
                thumb = ToolSettings.Number(ThumbKey, 64),
                last = FillsLibrary.Find(ToolSettings.Text(FillsActions.LastKey))?.Key ?? ToolSettings.Text(FillsActions.LastKey),
                finishes = Finishes(),
                paints = Paints(),
                paintLast = ToolSettings.Text(FillsPaints.LastKey),
                switches = FillsActions.Switches.ToDictionary(k => k, FillsActions.On),
                folders = new[]
                {
                    new { label = "Granite textures", path = textures, readOnly = true, count = all.Count(g => !g.Own), found = texturesFound },
                    new { label = "Saved granites", path = own, readOnly = false, count = all.Count(g => g.Own), found = true }
                }
            };
        }

        /// <summary>The drop-down tools the two tabs have a button for (Granite per piece; Finish swatch, Save paint palette).</summary>
        private static readonly string[] TabTools = { "fills.per-piece", "fills.finish-swatch", "lettering.paint-palette" };

        /// <summary>
        /// What the Finishes &amp; colors tab shows: the finish swatches (with the last granite's pictures), the paint
        /// colors, the paint used last, and the name of the granite the finish pictures come from (or null).
        /// </summary>
        private static object Colors()
        {
            var g = FillsLibrary.Find(ToolSettings.Text(FillsActions.LastKey));
            return new { finishes = Finishes(), paints = Paints(), paintLast = ToolSettings.Text(FillsPaints.LastKey), granite = g?.Name };
        }

        /// <summary>
        /// The Paint colors section: the owner's Lithichrome colors, the metallic paints, and gold, silver and copper leaf,
        /// each with its kind (Lithichrome, Metallic, Leaf), hex and a CSS look for the swatch (leaf: its gradient).
        /// </summary>
        private static object Paints()
        {
            return FillsPaints.All.Select(p => new { name = p.Name, kind = p.Kind, label = p.Label, hex = p.Hex, css = FillsPaints.Css(p), type = p.Type }).ToList();
        }

        /// <summary>
        /// The finish picker's swatches: id (Polish, Frost, Dusted, Rough, Pitched, Starburst), words, finish key (k), the shade in
        /// use (hex: blue or gray, FinishShades) and the last granite's
        /// picture for that finish (its library address, or null: the page then shows the shade).
        /// </summary>
        private static object Finishes()
        {
            var g = FillsLibrary.Find(ToolSettings.Text(FillsActions.LastKey));
            return FillsFinish.Picker.Select(f => new
            {
                id = f.ToString(),
                name = FillsFinish.Label(f),
                k = FillsFinish.K(f),
                hex = FinishShades.HexOf(FillsFinish.K(f)),
                help = FillsFinish.GrayWords(f),
                img = Picture(g, f)
            }).ToList();
        }

        // the address of a granite's picture for a finish, next to its thumbnail (Rock Pitch: the top pieces' rock face
        // photo; Steeled: the picture DeepCarve made, in Granite Fills\Steeled, owner 2026-12-10)
        private static string Picture(Granite g, GraniteFinish f)
        {
            try
            {
                if (g == null || string.IsNullOrEmpty(g.Thumb)) return null;
                var file = g.File(f, true) ?? g.File(f, false);
                if (file == null) return null;
                // both libraries and the made Steeled pictures are inside the DeepCarve folder (https://dclib.local/)
                if (FillsSteeled.IsMade(file))
                    return "https://dclib.local/Granite%20Fills/Steeled/" + (g.Own ? FillsSteeled.OwnSub : FillsSteeled.TexturesSub) + "/"
                           + Uri.EscapeDataString(System.IO.Path.GetFileName(g.Folder.TrimEnd('\\', '/'))) + "/" + FillsSteeled.FileName;
                // owner, 2026-12-12: a Sawn or Rock Pitch picture DeepCarve made from Polish.fil (Granite Fills\Made)
                if (FillsMade.IsMade(file))
                    return "https://dclib.local/Granite%20Fills/Made/" + (g.Own ? FillsSteeled.OwnSub : FillsSteeled.TexturesSub) + "/"
                           + Uri.EscapeDataString(System.IO.Path.GetFileName(g.Folder.TrimEnd('\\', '/'))) + "/" + System.IO.Path.GetFileName(file);
                var at = g.Thumb.LastIndexOf('/');
                return at < 0 ? null : g.Thumb.Substring(0, at + 1) + Uri.EscapeDataString(System.IO.Path.GetFileName(file));
            }
            catch { return null; }
        }

        // the saved order, each as the granite's key now (a key saved before 2026-12-05 becomes the Granite textures key);
        // favorites whose granite is gone (renamed, deleted) are skipped, never an error
        private static List<string> Favorites()
        {
            var keys = ToolSettings.Get<List<string>>(FavoritesKey) ?? new List<string>();
            return keys.Select(k => FillsLibrary.Find(k)?.Key).Where(k => k != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // the saved favorites with older keys turned into today's keys (keys of missing granites kept as they are)
        private static List<string> Saved()
        {
            var keys = ToolSettings.Get<List<string>>(FavoritesKey) ?? new List<string>();
            return keys.Select(k => FillsLibrary.Find(k)?.Key ?? k).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // the dragged order first; favorites the page doesn't show (granite missing for now) are kept after it
        private static object Order(List<string> shown)
        {
            var saved = Saved();
            var keys = shown.Concat(saved).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            ToolSettings.Put(FavoritesKey, keys);
            return Favorites();
        }

        private static object SetFavorite(string key, bool on)
        {
            var keys = Saved();
            keys.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
            if (on && FillsLibrary.Find(key) != null) keys.Add(key);
            ToolSettings.Put(FavoritesKey, keys);
            return Favorites();
        }
    }
}
