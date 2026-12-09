using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "My buttons" (owner answer 4, 2026-12-08): every DeepCarve menu entry that can be a button, and the ones this PC
    /// shows on the DeepCarve Tools toolbar, after the drop-downs (Workspace\ToolsToolbarHost.cs; still one row). Chosen in
    /// the My buttons window (Workspace\MyButtonsWindow.cs). Kept per PC in %LOCALAPPDATA%\DeepCarveForCorel\tools.json
    /// under <see cref="Key"/> (not a shop setting: each person picks their own). Nothing saved yet: <see cref="Defaults"/>.
    /// </summary>
    internal static class MyButtons
    {
        /// <summary>The tools.json key: a list of ids, in the order they show. Not a registered setting, so never shared.</summary>
        internal const string Key = "toolbar.my-buttons";

        /// <summary>A safety cap only (owner, 2026-12-08: 6 is not enough). The toolbar stays one row; if it gets wider
        /// than the screen, CorelDRAW cuts off its end, and the My buttons window says so.</summary>
        internal const int Most = 40;

        /// <summary>The buttons shown before anything is chosen: the three text tools.</summary>
        internal static readonly string[] Defaults = { "lettering.role-family", "lettering.role-names", "lettering.role-epitaph" };

        /// <summary>One entry that can be a button.</summary>
        internal sealed class Choice
        {
            public string Id;
            /// <summary>The words on the button.</summary>
            public string Caption;
            /// <summary>The drop-down (or "DeepCarve menu") it is listed under in the picker.</summary>
            public string Group;
            public string Tip;
        }

        // the DeepCarve menu's entries that are not tools of a drop-down (Help, Settings and the DeepCarve window already
        // have their own buttons at the end of the toolbar; About is not worth a button)
        private static readonly Choice[] MenuEntries =
        {
            new Choice { Id = "menu.shapebuilder", Caption = "Shape Builder", Group = "DeepCarve menu", Tip = "Opens the Shape Builder docker (with the selected stone, when one is selected)." },
            new Choice { Id = "menu.proof3d", Caption = "3D Proof", Group = "DeepCarve menu", Tip = "Opens the 3D Proof docker: the drawing's Shape Builder stones in 3D." },
            new Choice { Id = "menu.orders", Caption = "DeepCarve Orders", Group = "DeepCarve menu", Tip = "Shows or hides the DeepCarve Orders docker." },
            new Choice { Id = "menu.files", Caption = "DeepCarve Files", Group = "DeepCarve menu", Tip = "Starts DeepCarve Files (or brings it to the front)." },
        };

        /// <summary>The words on a tool's button: its menu caption, except the three text tools, whose menu words
        /// ("Family name" ...) say less on their own on a toolbar.</summary>
        internal static string ButtonCaption(string id, string caption)
        {
            switch (id)
            {
                case "lettering.role-family": return "Family name text";
                case "lettering.role-names": return "Names and dates text";
                case "lettering.role-epitaph": return "Epitaph text";
                // short words on a toolbar button (emblem plan 5.1, 2026-12-09)
                case EmblemTools.MarkId: return "Emblem";
                case EmblemTools.UnmarkId: return "Not emblem";
                case EmblemTools.CompoundId: return "Compound";
                case EmblemTools.UncompoundId: return "Uncompound";
                default: return ToolCatalog.Plain(caption);
            }
        }

        /// <summary>Every entry that can be a button: every tool of every drop-down that runs or opens a panel (in menu
        /// order), then the DeepCarve menu's own entries.</summary>
        internal static List<Choice> All()
        {
            var list = new List<Choice>();
            foreach (var t in ToolCatalog.All)
            {
                if (t == null || string.IsNullOrEmpty(t.Id) || (t.Run == null && t.Panel == null)) continue;
                string caption = t.Caption;
                if (t.LiveCaption != null) { try { caption = t.LiveCaption() ?? t.Caption; } catch { caption = t.Caption; } }
                list.Add(new Choice
                {
                    Id = t.Id, Caption = ButtonCaption(t.Id, caption), Group = t.Group,
                    Tip = (t.Tip ?? "") + (string.IsNullOrEmpty(t.Keys) ? "" : "\n\n" + t.Keys)
                });
            }
            list.AddRange(MenuEntries.Select(c => new Choice { Id = c.Id, Caption = c.Caption, Group = c.Group, Tip = c.Tip }));
            return list;
        }

        /// <summary>
        /// A saved list made safe: ids the add-on knows only (a tool removed later drops out), each once, in the saved
        /// order, at most <see cref="Most"/>. Null (nothing saved yet) gives <see cref="Defaults"/>; an empty list stays
        /// empty (every button was unticked on purpose).
        /// </summary>
        internal static List<string> Clean(IEnumerable<string> saved, ICollection<string> known)
        {
            var from = saved ?? Defaults;
            var list = new List<string>();
            foreach (var raw in from)
            {
                var id = (raw ?? "").Trim();
                if (id.Length == 0 || list.Contains(id) || (known != null && !known.Contains(id))) continue;
                list.Add(id);
                if (list.Count >= Most) break;
            }
            return list;
        }

        /// <summary>The buttons this PC shows, in order (see <see cref="Clean"/>).</summary>
        internal static List<Choice> Chosen()
        {
            var all = All();
            var byId = new Dictionary<string, Choice>(StringComparer.Ordinal);
            foreach (var c in all) if (!byId.ContainsKey(c.Id)) byId[c.Id] = c;
            List<string> saved = null;
            try { saved = ToolSettings.Get<List<string>>(Key); }
            catch (Exception ex) { Log.Write("my buttons: list not read: " + ex.Message); }
            return Clean(saved, byId.Keys).Select(id => byId[id]).ToList();
        }

        /// <summary>The ids saved (null when nothing is saved yet, so the defaults show).</summary>
        internal static List<string> SavedIds()
        {
            try { return ToolSettings.Get<List<string>>(Key); } catch { return null; }
        }

        /// <summary>Told after a new list is saved (the toolbar draws its buttons again).</summary>
        internal static event Action Changed;

        /// <summary>Saves this PC's list (tools.json only) and tells the toolbar.</summary>
        internal static void Save(IEnumerable<string> ids)
        {
            var list = Clean(ids ?? Enumerable.Empty<string>(), null);
            ToolSettings.Put(Key, list);
            Log.Write("my buttons: " + list.Count + " chosen");
            try { Changed?.Invoke(); } catch (Exception ex) { Log.Write("my buttons: toolbar not told: " + ex.Message); }
        }

        /// <summary>Back to the usual three (the saved list is removed).</summary>
        internal static void Reset()
        {
            ToolSettings.Put(Key, null);
            Log.Write("my buttons: back to the usual buttons");
            try { Changed?.Invoke(); } catch (Exception ex) { Log.Write("my buttons: toolbar not told: " + ex.Message); }
        }

        /// <summary>A button was pressed: runs its tool (with the keys held now) or its DeepCarve menu entry, after the click
        /// has finished (as the drop-downs do), so a dialog or a click on the drawing is not under it.</summary>
        internal static void Run(string id)
        {
            var m = Keyboard.Modifiers;
            var args = new ToolArgs { Ctrl = (m & ModifierKeys.Control) != 0, Shift = (m & ModifierKeys.Shift) != 0 };
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    switch (id)
                    {
                        case "menu.shapebuilder": Workspace.DeepCarveMenu.Command("shapebuilder"); break;
                        case "menu.proof3d": Workspace.DeepCarveMenu.Command("proof3d"); break;
                        case "menu.files": Workspace.DeepCarveMenu.Command("files"); break;
                        case "menu.orders": Workspace.DeepCarveCommands.Run("docker"); break;
                        default: ToolCatalog.Run(id, args); break;
                    }
                }
                catch (Exception ex) { Log.Write("my buttons: " + id + " failed: " + ex.Message); }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }
    }
}
