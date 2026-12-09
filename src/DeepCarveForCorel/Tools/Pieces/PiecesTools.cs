using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The granite piece tools: snapping on/off and redrawing the joint lines in the Shapes drop-down ("Granite pieces"
    /// section); marking a shape as a piece (or not) in the Granite drop-down ("Pieces", owner 2026-12-06). The automatic part is in <see cref="Pieces"/>.
    /// On/off settings are numbers: 1 = on, 0 = off (Unit "on/off").
    /// </summary>
    internal static class PiecesTools
    {
        private const string Section = "Granite pieces";
        private static ToolDef _snap;

        private static System.IO.FileSystemWatcher _watch;

        /// <summary>The Settings page can change snapping too: the Snap together caption follows the saved setting
        /// (once; ToolCatalog.StartHooks calls it, after Pieces.Start).</summary>
        internal static void WatchSettings()
        {
            if (_watch != null) return;
            try
            {
                var dir = System.IO.Path.GetDirectoryName(ToolSettings.FilePath);
                System.IO.Directory.CreateDirectory(dir);
                _watch = new System.IO.FileSystemWatcher(dir, System.IO.Path.GetFileName(ToolSettings.FilePath))
                {
                    NotifyFilter = System.IO.NotifyFilters.LastWrite | System.IO.NotifyFilters.FileName
                };
                System.IO.FileSystemEventHandler changed = (o, e) => { try { Pieces.SnapOn(); } catch { } };
                _watch.Changed += changed;
                _watch.Created += changed;
                _watch.Renamed += (o, e) => changed(o, e);
                _watch.EnableRaisingEvents = true;
            }
            catch (System.Exception ex) { Log.Write("pieces: settings not watched: " + ex.Message); }
        }

        private static string SnapCaption(bool on) => "Snap together: " + (on ? "On" : "Off");

        /// <summary>Shows the snapping state in the tool's caption (called whenever the setting is read or changed).</summary>
        internal static void ShowSnap(bool on)
        {
            var t = _snap;
            if (t != null) t.Caption = SnapCaption(on);
        }

        internal static IEnumerable<ToolDef> Tools()
        {
            _snap = new ToolDef
            {
                Id = "shapes.pieces-snap", Group = "Shapes", Section = Section, Caption = SnapCaption(Pieces.On(Pieces.SnapKey)),
                Tip = "Turns snapping on or off. When on, a granite piece let go near the top of the piece below it drops onto it "
                    + "(and is centered on it when the setting says so). The snap distance is in Settings.",
                Run = a => { Pieces.ToggleSnap(); }
            };
            yield return _snap;
            yield return new ToolDef
            {
                Id = "shapes.pieces-mark", Group = "Granite", Section = "Pieces", Caption = "Mark as granite piece",
                Keys = "Hold Ctrl to clear the mark (decided automatically again).",
                Tip = "Makes the selected shapes granite pieces: they snap onto other pieces, get joint lines where they touch, "
                    + "and what sits on them moves with them.",
                Run = a => Pieces.Mark(a, "1", a.Ctrl ? "Clear piece mark" : "Mark as granite piece")
            };
            yield return new ToolDef
            {
                Id = "shapes.pieces-unmark", Group = "Granite", Section = "Pieces", Caption = "Not a granite piece",
                Keys = "Hold Ctrl to clear the mark (decided automatically again).",
                Tip = "The selected shapes are never granite pieces, even with granite on them. They still move with the piece they sit on.",
                Run = a => Pieces.Mark(a, "0", a.Ctrl ? "Clear piece mark" : "Not a granite piece")
            };
            yield return new ToolDef
            {
                Id = "shapes.pieces-joints", Group = "Shapes", Section = Section, Caption = "Redraw joint lines",
                Tip = "Draws the thin gray lines where granite pieces touch on this page again (or takes them away when joint lines are off). "
                    + "Joint lines are left off plot pages.",
                Run = Pieces.Redraw
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = Pieces.SnapKey, Group = "Shapes", Label = "Snap together",
                Help = "A granite piece let go near the top of the piece below it drops onto it.",
                Unit = "on/off", Default = 1, Min = 0, Max = 1
            };
            yield return new SettingDef
            {
                Key = Pieces.DistanceKey, Group = "Shapes", Label = "Snap distance",
                Help = "How close a piece's bottom must come to the top of the piece below for it to snap.",
                Unit = "in", Default = 1.0, Min = 0.05, Max = 12
            };
            yield return new SettingDef
            {
                Key = Pieces.CenterKey, Group = "Shapes", Label = "Center tablets when snapping",
                Help = "A snapped piece is centered on the piece below when its middle is already near the middle.",
                Unit = "on/off", Default = 1, Min = 0, Max = 1
            };
            yield return new SettingDef
            {
                Key = Pieces.JointsKey, Group = "Shapes", Label = "Show joint lines",
                Help = "A thin light gray line where two granite pieces touch. Never on plot pages.",
                Unit = "on/off", Default = 1, Min = 0, Max = 1
            };
            yield return new SettingDef
            {
                Key = Pieces.RideKey, Group = "Shapes", Label = "Move items with their granite piece",
                Help = "Moving a piece also moves what sits half or more on it (lettering, art, a die on its base). Not when resizing or turning.",
                Unit = "on/off", Default = 1, Min = 0, Max = 1
            };
        }
    }
}
