using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The granite's automatic behavior, always on the document the event is about (never simply the active one,
    /// so Save All can't gray or restore the wrong drawing):
    ///   open:        the drawing's window zooms to fit the page (setting tools.zoom-on-open, on by default);
    ///                a grayed drawing asks "Bring the granite back?" and does it without marking the file changed;
    ///   before save: a drawing showing granite asks to save it grayscale (a much smaller file);
    ///   after save:  the granite comes back on screen (on by default).
    /// Drawings with no granite are never asked about, and each drawing is asked once per session.
    /// </summary>
    internal static class FillsAuto
    {
        private static bool _started;
        /// <summary>Per drawing, this session: the answer to "save it grayscale?".</summary>
        private static readonly Dictionary<string, bool> GrayAnswer = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Drawings grayed for the save under way, to bring back after it.</summary>
        private static readonly List<Document> Grayed = new List<Document>();

        public static void Start()
        {
            if (_started) return;
            _started = true;
            DocumentEvents.Opened += Opened;
            DocumentEvents.BeforeSave += BeforeSave;
            DocumentEvents.AfterSave += AfterSave;
            DocumentEvents.Closing += d => { GrayAnswer.Remove(Key(d)); Grayed.RemoveAll(x => Same(x, d, null)); };
        }

        /// <summary>The setting (on by default): zoom to fit the page when a drawing opens.</summary>
        internal const string ZoomKey = "tools.zoom-on-open";

        private static void Opened(Document d, string file)
        {
            if (d != null && ToolSettings.Flag(ZoomKey, true)) ZoomToPage(d);
            if (d == null || !FillsActions.On(FillsActions.AskRestoreOnOpen) || !MayHaveGranite(d)) return;
            FillsGranite.Count(d, out _, out int grayed);
            if (grayed == 0) return;
            if (!ToolDialogs.Confirm("Granite", "This drawing was saved in grayscale. Bring back the granite?", "Bring back", "Not now")) return;
            bool dirty = d.Dirty;
            FillsLibrary.All(true);
            FillsResult r;
            try { r = FillsGranite.OnDocument(d, "Bring back granite", parts => { var x = FillsGranite.Restore(parts); FillsGranite.MarkDoc(d); return x; }); }
            finally { try { d.Dirty = dirty; } catch { } }
            Log.Write("tools: granite back on open, " + r.Done + " shapes");
            if (r.Missing.Count > 0) ToolDialogs.Info("Granite", r.MissingText());
        }

        private static void BeforeSave(Document d, string file)
        {
            if (d == null || !FillsActions.On(FillsActions.AskGrayOnSave) || !MayHaveGranite(d)) return;
            FillsGranite.Count(d, out int showing, out _);
            if (showing == 0) return;
            var key = Key(d);
            if (!GrayAnswer.TryGetValue(key, out bool yes))
            {
                yes = ToolDialogs.Confirm("Granite", "Save \"" + ToolPaths.DocName(d) + "\" in grayscale? The file stays small and the granite comes back when it is opened.",
                                          "Save in grayscale", "Keep the granite");
                GrayAnswer[key] = yes;
            }
            if (!yes) return;
            Grayed.Add(d);   // first: if graying stops half-way, what was grayed still comes back after the save
            var r = FillsGranite.OnDocument(d, "Set Grayscale", FillsGranite.Gray);
            if (r.Done == 0) Grayed.Remove(d);
            Log.Write("tools: grayscale before save, " + r.Done + " shapes");
        }

        private static void AfterSave(Document d, string file)
        {
            if (d == null) return;
            int i = Grayed.FindIndex(x => Same(x, d, file));
            if (i < 0) return;
            Grayed.RemoveAt(i);
            GrayAnswer[Key(d)] = true;   // after "Save As" the drawing has a new name: keep the answer for it
            if (!FillsActions.On(FillsActions.RestoreAfterSave)) return;
            bool dirty = d.Dirty;
            FillsResult r;
            try { r = FillsGranite.OnDocument(d, "Bring back granite", FillsGranite.Restore); }
            finally { try { d.Dirty = dirty; } catch { } }
            Log.Write("tools: granite back after save, " + r.Done + " shapes");
        }

        // the opened drawing's own window shows its whole page (never another drawing's window)
        private static void ZoomToPage(Document d)
        {
            try
            {
                var w = d.ActiveWindow;
                if (w == null) return;
                w.ActiveView.ToFitPage();
            }
            catch (Exception ex) { Log.Write("tools: zoom to page on open failed: " + ex.Message); }
        }

        // cheap first look: our mark on the document
        private static bool MayHaveGranite(Document d)
        {
            return ToolKit.GetDocTag(d, FillsGranite.TagName) == "Yes";
        }

        private static string Key(Document d)
        {
            try { return string.IsNullOrEmpty(d.FullFileName) ? "~" + d.Name : d.FullFileName; } catch { return "?"; }
        }

        private static bool Same(Document a, Document b, string file)
        {
            if (ReferenceEquals(a, b)) return true;
            try { return Key(a) == Key(b) || (file != null && string.Equals(a.FullFileName, file, StringComparison.OrdinalIgnoreCase)); }
            catch { return false; }
        }
    }
}
