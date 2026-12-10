using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One design tool: an entry of a DeepCarve Tools drop-down (and of the DeepCarve menu).</summary>
    public sealed class ToolDef
    {
        /// <summary>"group.name", e.g. "lines.blastable". Logged and used by test scripts.</summary>
        public string Id;
        /// <summary>The drop-down it is in: one of <see cref="ToolCatalog.Groups"/>.</summary>
        public string Group;
        /// <summary>A heading inside the drop-down (entries with the same section are listed together), or null.</summary>
        public string Section;
        /// <summary>A submenu inside its section (e.g. "Leaf" in the Paint menu): entries with the same Sub are listed together in it, or null.</summary>
        public string Sub;
        /// <summary>The entry's words, e.g. "Set stroke width". Sentence case, and no "…" at the end (owner, 2026-12-06), also
        /// when the tool opens a window or asks something.</summary>
        public string Caption;
        /// <summary>A caption worked out each time the menu opens (e.g. "Hide effects" / "Show effects" for the active drawing),
        /// or null to show <see cref="Caption"/>.</summary>
        public Func<string> LiveCaption;
        /// <summary>What it does, one or two sentences (the tooltip).</summary>
        public string Tip;
        /// <summary>What holding Ctrl / Shift does, e.g. "Hold Ctrl to change the width first." (shown in the tooltip), or null.</summary>
        public string Keys;
        /// <summary>The work. Null when the entry only opens <see cref="Panel"/>.</summary>
        public Action<ToolArgs> Run;
        /// <summary>A panel of the DeepCarve Tools docker this entry opens (e.g. "fills"), or null.</summary>
        public string Panel;
    }

    /// <summary>How the tool was started.</summary>
    public sealed class ToolArgs
    {
        /// <summary>Ctrl was held when the entry was clicked.</summary>
        public bool Ctrl;
        /// <summary>Shift was held when the entry was clicked.</summary>
        public bool Shift;
        /// <summary>Extra values when a panel or test script starts the tool (may be null).</summary>
        public IDictionary<string, object> Values;
    }

    /// <summary>A preset number a tool uses (shown on the DeepCarve Settings docker).</summary>
    public sealed class SettingDef
    {
        public string Key;          // "lines.blastable"
        public string Group;        // drop-down it belongs to
        public string Label;        // "Stencil stroke width"
        public string Help;         // one sentence
        public string Unit = "in";  // "in", "%", "°", "px", "" ...
        public double Default;
        public double Min;
        public double Max = 1000;
        /// <summary>Null (worked out: a number, or on/off when Unit is "on/off"), "text" or "choice" (one of <see cref="Options"/>).</summary>
        public string Kind;
        /// <summary>The choices of a "choice" setting, shown as a drop-down on the Settings page.</summary>
        public string[] Options;
        /// <summary>The default of a "text" or "choice" setting (a choice falls back to its first option).</summary>
        public string DefaultText;
        /// <summary>The DeepCarve Settings docker section it is shown in ("shop", "files", "lettering", "engraving", "panels",
        /// "tolerances", "colors", "granite", "shapes", "shapebuilder", "plot", "proofs", "pricing", "advanced"). Null: worked
        /// out from the key (<see cref="SettingSections.Of"/>). Kind may also be "folder" (a folder path) or "colorRules".</summary>
        public string Section;
    }

    /// <summary>
    /// Every design tool, by drop-down. Each group's tools live in their own class
    /// (Tools\&lt;Group&gt;\*Tools.cs), which lists them in Tools() and its presets in Settings().
    /// </summary>
    public static class ToolCatalog
    {
        /// <summary>
        /// The DeepCarve Tools toolbar's drop-downs, in order. The same names are the DeepCarve menu's submenus and the
        /// tabs of the DeepCarve Tools docker. (First names: Fills is Granite, Text is Lettering; the Macros drop-down
        /// was retired and its useful tools moved to Arrange. Tool ids keep their first names.) Paint, Design and Library
        /// were added 2026-12-06 (owner); the Library has Import Monu-Cad since 2026-12-08 (LibraryTools). Effects (Chisel bevel,
        /// Remove bevels, Hide / Show effects) was added in toolbar round 2, the same day. Emblems (Mark as emblem, Not an
        /// emblem; EmblemTools) is its own drop-down since 2026-12-09 (owner Q1, 2026-12-08: not inside the Library).
        /// </summary>
        public static readonly string[] Groups = { "Granite", "Paint", "Panels", "Lettering", "Shapes", "Effects", "Design", "Library", "Emblems", "Lines", "Plot", "Arrange" };

        /// <summary>
        /// The order of the sections in a drop-down where it is not simply the order the catalogs first name them in
        /// (toolbar round 2, 2026-12-06): the piece tools sit above More in Granite, the outline looks open the Lettering
        /// menu, and Ready to cut opens the Plot menu. Sections not listed follow, in the order they are first named.
        /// </summary>
        private static readonly Dictionary<string, string[]> SectionOrder = new Dictionary<string, string[]>
        {
            ["Granite"] = new[] { "Granite", "This drawing", "Pieces", "More" },
            ["Lettering"] = new[] { "Outlines", "Size" },
            ["Plot"] = new[] { "Ready to cut", "Plot page" },
        };

        private static int SectionRank(string group, string section, int firstSeen)
        {
            if (!SectionOrder.TryGetValue(group ?? "", out var order)) return firstSeen;
            int i = Array.IndexOf(order, section ?? "");
            return i >= 0 ? i : order.Length + firstSeen;
        }

        /// <summary>A drop-down's name as it is now: an older name ("Fills", "Text", "Macros") is mapped to the new one.</summary>
        public static string GroupName(string group)
        {
            switch (group)
            {
                case "Fills": return "Granite";
                case "Text": return "Lettering";
                case "Macros": return "Arrange";
                default: return group;
            }
        }

        private static List<ToolDef> _tools;
        private static List<SettingDef> _settings;

        public static IReadOnlyList<ToolDef> All { get { Load(); return _tools; } }
        public static IReadOnlyList<SettingDef> Settings { get { Load(); return _settings; } }

        public static IEnumerable<ToolDef> InGroup(string group) => All.Where(t => t.Group == group);
        public static ToolDef Find(string id) => All.FirstOrDefault(t => t.Id == id);
        public static SettingDef Setting(string key) => Settings.FirstOrDefault(s => s.Key == key);

        private static bool _hooksStarted;

        /// <summary>
        /// Starts the automatic behavior of the tool groups (once, in this fixed order), the first time the tool list is
        /// read. It used to start from inside each group's Tools() or a static constructor, so the order depended on
        /// which class was touched first. A hook that fails is logged and its group is still listed.
        /// (Pieces.Start also runs when CorelDRAW's document events start; every Start is safe to call twice.)
        /// </summary>
        internal static void StartHooks()
        {
            if (_hooksStarted) return;
            _hooksStarted = true;
            void Hook(string what, Action start)
            {
                try { start(); }
                catch (Exception ex) { Log.Write("tools: " + what + " not started: " + ex.Message); }
            }
            Hook("granite open/save", FillsAuto.Start);             // zoom on open, grayscale save
            Hook("panel line width", PanelsLineWidth.Start);       // panels keep their line width when resized
            Hook("stone preview", ShapesPreview.Watch);            // the old stone preview is kept out of saved files
            Hook("page naming", ArrangePages.Watch);               // new drawings get their page names
            Hook("granite pieces", Pieces.Start);                  // snapping, riders and joint lines
            Hook("snap caption", PiecesTools.WatchSettings);       // the Snap together caption follows the Settings page
            Hook("letter counter", LetteringCount.Hook);           // the proof info bar's letter counter
            Hook("effects caption", EffectsToggle.Watch);          // Hide / Show effects caption looked at again on open / activate
        }

        private static void Load()
        {
            if (_tools != null) return;
            StartHooks();
            var tools = new List<ToolDef>();
            var settings = new List<SettingDef>();
            void Add(string what, Func<IEnumerable<ToolDef>> t, Func<IEnumerable<SettingDef>> s)
            {
                try
                {
                    // listed first, then added: a group that fails half-way adds nothing rather than half its tools
                    var tt = (t?.Invoke() ?? Enumerable.Empty<ToolDef>()).Where(x => x != null).ToList();
                    var ss = (s?.Invoke() ?? Enumerable.Empty<SettingDef>()).Where(x => x != null).ToList();
                    foreach (var x in tt) x.Group = GroupName(x.Group);
                    foreach (var x in ss) x.Group = GroupName(x.Group);
                    tools.AddRange(tt);
                    // a key listed twice would show twice on the Settings page: the first one wins
                    foreach (var x in ss) if (!settings.Any(y => y.Key == x.Key)) settings.Add(x);
                }
                catch (Exception ex) { Log.Write("tools: " + what + " not listed: " + ex.Message); }
            }
            // One line per catalog class. New features add their own line at the end of this list.
            Add("fills", FillsTools.Tools, FillsTools.Settings);
            Add("panels", PanelsTools.Tools, PanelsTools.Settings);
            Add("text", TextTools.Tools, TextTools.Settings);
            Add("shapes", ShapesTools.Tools, ShapesTools.Settings);
            Add("lines", LinesTools.Tools, LinesTools.Settings);
            Add("plot", PlotTools.Tools, PlotTools.Settings);
            Add("arrange", ArrangeTools.Tools, ArrangeTools.Settings);
            Add("pieces", PiecesTools.Tools, PiecesTools.Settings);
            Add("engraving", EngravingTools.Tools, EngravingTools.Settings);
            Add("extras", ExtrasTools.Tools, ExtrasTools.Settings);
            Add("design-checks", DesignCheckTools.Tools, DesignCheckTools.Settings);
            Add("fills-special", FillsSpecialTools.Tools, FillsSpecialTools.Settings);
            Add("lettering-more", LetteringTools.Tools, LetteringTools.Settings);
            Add("shapes-more", ShapesMoreTools.Tools, ShapesMoreTools.Settings);
            Add("shapebuilder", ShapeBuilder.ShapeBuilderTools.Tools, ShapeBuilder.ShapeBuilderTools.Settings);
            Add("engrave-by-color", EngravingByColor.Tools, EngravingByColor.Settings);
            Add("storage", StorageSettings.Tools, StorageSettings.Settings);
            Add("window", WindowTools.Tools, WindowTools.Settings);
            Add("library", LibraryTools.Tools, LibraryTools.Settings);   // Import Monu-Cad (round 10, 2026-12-08)
            Add("quote-art", ShapeBuilder.SbArt.Tools, ShapeBuilder.SbArt.Settings);   // Mark for the quote (round 11, 2026-12-08)
            Add("lettering-styles", LetteringStyleTools.Tools, LetteringStyleTools.Settings);   // Lettering styles (round 11, 2026-12-08)
            Add("emblems", EmblemTools.Tools, EmblemTools.Settings);   // Mark as emblem / Not an emblem (owner Q1, emblems round 1, 2026-12-09)
            Add("proof3d-carve", () => Enumerable.Empty<ToolDef>(), DeepCarve.Corel.Proof3D.Proof3DCarve.Settings);   // the engraving carved in 3D: depths (owner, 2026-12-09)
            Add("proof3d-exact", () => Enumerable.Empty<ToolDef>(), DeepCarve.Corel.Proof3D.Exact3D.Settings);   // exact 3D (OpenCascade), branch opencascade (owner, 2026-12-09)
            Add("proof3d-safe", () => Enumerable.Empty<ToolDef>(), DeepCarve.Corel.Proof3D.Proof3DSteps.Settings);   // 3D face pictures: switches turned off on this PC after a crash (2026-12-09)
            _settings = settings;
            // A tool added by a later catalog (e.g. Extras) joins the section it names where that section first
            // appears in its group, instead of starting a second copy of the section at the end. Stable: the group
            // order and the order inside each section are kept; SectionOrder moves a few sections up.
            _tools = tools.GroupBy(t => t.Group ?? "")
                          .SelectMany(g => g.GroupBy(t => t.Section ?? "")
                                            .Select((x, i) => (x, rank: SectionRank(g.Key, x.Key, i)))
                                            .OrderBy(p => p.rank)
                                            .SelectMany(p => p.x))
                          .ToList();
        }

        private static int _activeDepth;
        /// <summary>True while a tool runs from start to end (<see cref="Run(string, ToolArgs)"/>, or a DeepCarve Tools docker
        /// panel action), also while it waits for clicks on the drawing or shows a dialog, before and after
        /// ToolKit.Run. The DeepCarve window does not read the drawing then.
        /// Nested runs are counted.</summary>
        public static bool Active => _activeDepth > 0;

        /// <summary>Marks a tool as active until the returned object is disposed (use with <c>using</c>).</summary>
        internal static IDisposable BeginActive() { _activeDepth++; return new ActiveMark(); }

        private sealed class ActiveMark : IDisposable
        {
            private bool _done;
            public void Dispose() { if (_done) return; _done = true; if (_activeDepth > 0) _activeDepth--; }
        }

        /// <summary>Runs a tool by id, as a click with the keys held now would.</summary>
        public static void Run(string id)
        {
            var m = Keyboard.Modifiers;
            Run(id, new ToolArgs { Ctrl = (m & ModifierKeys.Control) != 0, Shift = (m & ModifierKeys.Shift) != 0 });
        }

        /// <summary>Runs a tool. A <see cref="ToolStop"/> is shown as a note; any other failure is logged and shown.</summary>
        public static void Run(string id, ToolArgs args)
        {
            // the whole tool, also while it waits for clicks or shows a dialog: the DeepCarve window waits for it
            using (BeginActive()) RunTool(id, args, false);
        }

        /// <summary>
        /// Runs a tool for the DeepCarve window: as <see cref="Run(string, ToolArgs)"/>, but a refusal or failure is not
        /// shown in a box; it is thrown as a <see cref="ToolStop"/> with the same words, so the window's footer says
        /// "Can't change" and never "Done" for a tool that refused or failed.
        /// </summary>
        public static void RunForWindow(string id, ToolArgs args)
        {
            using (BeginActive()) RunTool(id, args, true);
        }

        private static void RunTool(string id, ToolArgs args, bool forWindow)
        {
            var t = Find(id);
            if (t == null) { Log.Write("tool: unknown " + id); if (forWindow) throw new ToolStop("This tool is not in this add-on."); return; }
            // A tool that only opens its Tools docker tab is let through (the tab's own actions are locked there), and so is
            // Edit artboard (it only opens the DeepCarve window, which shows values but refuses changes while locked).
            // Every other tool needs an active DeepCarve subscription (SubscriptionLock; switched off until DeepCarve supports it).
            bool gated = !(t.Run == null && t.Panel != null) && t.Id != ArrangeTools.EditArtboardId;
            if (gated && forWindow) SubscriptionLock.Require();   // throws the plain words when locked
            else if (gated && !SubscriptionLock.Check(Plain(t.Caption))) return;
            Log.Write("tool: " + id + (args.Ctrl ? " +ctrl" : "") + (args.Shift ? " +shift" : ""));
            // Plot work (plot pages, marks, cut files) is never design time: the order time tracker ignores it. Told by the
            // id, so Gray design from outlines and Make cuttable (lines.*, in the Plot menu since round 2) count as before.
            IDisposable notTimed = null;
            if (t.Id.StartsWith("plot.", StringComparison.Ordinal)) { try { notTimed = Orders.OrderTimer.NotTimed(); } catch { } }
            try
            {
                if (t.Run == null && t.Panel != null) { ToolsDocker.Show(t.Panel); return; }
                t.Run?.Invoke(args);
            }
            catch (ToolStop stop) { if (forWindow) throw; ToolDialogs.Info(Plain(t.Caption), stop.Message); }
            catch (Exception ex)
            {
                var inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                if (inner is ToolStop s2) { if (forWindow) throw new ToolStop(s2.Message); ToolDialogs.Info(Plain(t.Caption), s2.Message); return; }
                Log.Write("tool: " + id + " failed: " + inner);
                ToolKit.Redraw();
                if (forWindow) throw new ToolStop("This did not work: " + inner.Message + ". If it changed part of the drawing, Edit > Undo (Ctrl+Z) puts it back.");
                ToolDialogs.Info(Plain(t.Caption), "This did not work: " + inner.Message + "\n\nIf it changed part of the drawing, Edit > Undo (Ctrl+Z) puts it back. Details are in " + Log.FilePath + ".");
            }
            finally { notTimed?.Dispose(); }
        }

        /// <summary>A caption without a trailing "…" (none has one since 2026-12-06; kept for safety).</summary>
        public static string Plain(string caption) => (caption ?? "").TrimEnd('…', '.', ' ');

        /// <summary>
        /// The plain caption of each tool by id, as the toolbar shows it (its live caption when it has one), for the pages
        /// that show tool buttons: the DeepCarve window and the Tools docker. A tool that is not in the catalog shows its id.
        /// </summary>
        internal static Dictionary<string, string> Captions(IEnumerable<string> ids)
        {
            var caps = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var id in ids ?? Enumerable.Empty<string>())
            {
                if (id == null || caps.ContainsKey(id)) continue;
                string c = null;
                try { var t = Find(id); c = t == null ? null : Plain(t.LiveCaption?.Invoke() ?? t.Caption); }
                catch (Exception ex) { Log.Write("tool captions: " + id + ": " + ex.Message); }
                caps[id] = string.IsNullOrWhiteSpace(c) ? id : c;
            }
            return caps;
        }
    }
}
