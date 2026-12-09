using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Artboards
{
    /// <summary>What the page is told about an order's artboard.</summary>
    public sealed class ArtboardInfo
    {
        public string OrderId { get; set; }
        public string FilePath { get; set; }
        public string Name { get; set; }
        public bool Created { get; set; }              // true when a new, empty artboard was made
    }

    /// <summary>
    /// The artboard of an order: one CorelDRAW document per order, kept on this PC as
    /// &lt;DeepCarve folder&gt;\Orders\&lt;order&gt;\&lt;order&gt;.cdr (by default Documents\DeepCarve\Orders). Opening an order opens (or creates) that
    /// document; the order a document belongs to is read back from where it is saved.
    /// Pulling the working file from DeepCarve arrives with the Phase 1/2 API.
    /// </summary>
    public sealed class ArtboardService
    {
        private readonly object _corelApp;
        /// <summary>The CorelDRAW application this service was made with (null without CorelDRAW).</summary>
        internal object CorelApp => _corelApp;
        private string _lastActive;
        private Action<string> _onActiveChanged;
        private Action<Action> _defer;
        private bool _opening;                         // the docker itself is opening a document
        private static System.Windows.Threading.DispatcherTimer _autosave;   // one per CorelDRAW process
        private static ArtboardService _autosaveOwner;                      // the newest docker's service
        private Action<string, string> _onAutosaved;   // (orderId, time)
        private static int _busy;                      // a docker request is using CorelDRAW

        /// <summary>Marks CorelDRAW as in use by a docker request: autosave waits until it is released.</summary>
        public IDisposable Hold() { _busy++; return new Release(); }
        private sealed class Release : IDisposable
        {
            private bool _done;
            public void Dispose() { if (!_done) { _done = true; _busy--; } }
        }

        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetCapture();

        /// <summary>False while a CorelDRAW dialog is open or the mouse is held down (a drag in progress).</summary>
        private bool HostIdle()
        {
            try
            {
                var app = _corelApp as Application;
                if (app == null) return false;
                if (GetCapture() != IntPtr.Zero) return false;
                return IsWindowEnabled(new IntPtr(app.AppWindow.Handle));
            }
            catch { return false; }
        }

        public ArtboardService(object corelApp) { _corelApp = corelApp; }

        /// <summary>Where order drawings go: &lt;DeepCarve folder&gt;\Orders (the DeepCarve folder setting;
        /// by default Documents\DeepCarve\Orders).</summary>
        public static string Root
        {
            get
            {
                try { return Tools.ToolPaths.Own("Orders"); }
                catch (Exception ex) { Log.Write("artboard: orders folder not usable, the default is used: " + ex.Message); return LegacyRoot; }
            }
        }

        /// <summary>The first orders folder (Documents\DeepCarve\Orders). Drawings saved there before the DeepCarve
        /// folder was changed are still found and opened from there.</summary>
        public static string LegacyRoot => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DeepCarve", "Orders");

        /// <summary>The order's folder and file name: the one rule in <see cref="Proofs.ProofService.SafeName"/>.</summary>
        private static string SafeName(string orderId) => Proofs.ProofService.SafeName(orderId);

        /// <summary>Every orders folder to look in: the one set now first, then those of DeepCarve folders used
        /// before (<see cref="Tools.ToolPaths.FormerRoots"/>), then the first one (<see cref="LegacyRoot"/>).</summary>
        public static System.Collections.Generic.List<string> Roots
        {
            get
            {
                var list = new System.Collections.Generic.List<string> { Root };
                try { foreach (var r in Tools.ToolPaths.FormerRoots) list.Add(Path.Combine(r, "Orders")); }
                catch (Exception ex) { Log.Write("artboard: former orders folders not read: " + ex.Message); }
                list.Add(LegacyRoot);
                return list.Where(r => !string.IsNullOrWhiteSpace(r))
                           .GroupBy(r => r.TrimEnd('\\'), StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            }
        }

        /// <summary>The order's folders that exist, in <see cref="Roots"/> order (the one set now first).</summary>
        public static System.Collections.Generic.List<string> OrderFolders(string orderId)
        {
            var safe = SafeName(orderId);
            var list = new System.Collections.Generic.List<string>();
            foreach (var r in Roots)
            {
                var dir = Path.Combine(r, safe);
                try { if (Directory.Exists(dir)) list.Add(dir); } catch { }
            }
            return list;
        }

        private static string PathFor(string orderId)
        {
            var safe = SafeName(orderId);
            var path = Path.Combine(Root, safe, safe + ".cdr");
            if (File.Exists(path)) return path;
            // an order drawn before the DeepCarve folder was changed stays where it is
            foreach (var r in Roots)
            {
                var older = Path.Combine(r, safe, safe + ".cdr");
                try { if (File.Exists(older)) return older; } catch { }
            }
            return path;
        }

        /// <summary>The order a drawing saved at <paramref name="full"/> is the artboard of (…\Orders\&lt;order&gt;\&lt;order&gt;.cdr,
        /// in the orders folder now set, one used before, or the first one), or null.</summary>
        public static string OrderOfFile(string full)
        {
            try
            {
                if (string.IsNullOrEmpty(full)) return null;
                if (!string.Equals(Path.GetExtension(full), ".cdr", StringComparison.OrdinalIgnoreCase)) return null;
                bool under = false;
                foreach (var r in Roots)
                    if (full.StartsWith(r.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) { under = true; break; }
                if (!under) return null;
                var stem = Path.GetFileNameWithoutExtension(full);
                // the file sits in a folder of the same name
                return string.Equals(Path.GetFileName(Path.GetDirectoryName(full)), stem, StringComparison.OrdinalIgnoreCase) ? stem : null;
            }
            catch { return null; }
        }

        /// <summary>Opens the order's artboard: brings it to the front if it is already open,
        /// opens its saved file, or makes a new one.</summary>
        public ArtboardInfo Open(string orderId)
        {
            if (string.IsNullOrWhiteSpace(orderId)) throw new InvalidOperationException("No order was given.");
            var app = App();
            var path = PathFor(orderId);
            var created = false;

            // While the docker opens the document itself the watcher stays quiet: the page learns of its
            // own open from the reply, so only document switches made in CorelDRAW move the docker.
            _opening = true;
            try
            {
            Document doc = null;
            foreach (Document d in app.Documents)
            {
                string full = null;
                try { full = d.FullFileName; } catch { /* never saved */ }
                if (!string.IsNullOrEmpty(full) && string.Equals(full, path, StringComparison.OrdinalIgnoreCase)) { doc = d; break; }
            }

            if (doc != null) doc.Activate();
            else if (File.Exists(path)) doc = app.OpenDocument(path, 0);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                doc = app.CreateDocument();
                try { doc.SaveAs(path); }               // saved at once so the document is tied to its order
                catch
                {
                    // do not leave a stray untitled document behind
                    try { doc.Dirty = false; ((IVGDocument)doc).Close(); } catch { /* best effort */ }
                    throw;
                }
                created = true;
                Log.Write("artboard created: " + path);
            }
            }
            finally { _opening = false; _lastActive = ActiveOrderId(); }

            return new ArtboardInfo { OrderId = orderId, FilePath = path, Name = Path.GetFileName(path), Created = created };
        }

        /// <summary>Puts a saved proof or plot file onto the order's artboard (opening it first if needed).</summary>
        public void Place(string orderId, string filePath)
        {
            Open(orderId);
            var app = App();
            var doc = app.ActiveDocument;
            if (doc == null || OrderOf(doc) == null)
                throw new InvalidOperationException("The order drawing could not be brought to the front.");
            doc.ActiveLayer.Import(filePath, cdrFilter.cdrAutoSense, null);
            Log.Write("placed on artboard: " + filePath);
        }

        /// <summary>Turns the timed save of open order artboards on or off. Only the order's own .cdr is
        /// saved, in place: there is always exactly one master file per order.</summary>
        public void ConfigureAutosave(bool enabled, int minutes, Action<string, string> onSaved)
        {
            _onAutosaved = onSaved ?? _onAutosaved ?? _autosaveOwner?._onAutosaved;
            _autosaveOwner = this;
            if (_autosave == null)
            {
                _autosave = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background);
                _autosave.Tick += (s, e) => _autosaveOwner?.SaveOpenArtboards();
            }
            _autosave.Stop();
            _typingSaid = false;
            if (!enabled) return;
            _autosaveEvery = TimeSpan.FromMinutes(Math.Max(1, Math.Min(120, minutes)));
            _autosave.Interval = _autosaveEvery;
            _autosave.Start();
        }

        private static TimeSpan _autosaveEvery = TimeSpan.FromMinutes(5);
        private static bool _typingSaid;                // "waits while typing" logged once per wait
        private static readonly TimeSpan TypingRetry = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan TextToolIdle = TimeSpan.FromMinutes(5);   // the Text tool in hand, nothing edited
        private static DateTime? _textIdleSince;        // first look that found the Text tool in hand with nothing edited

        private void SaveOpenArtboards()
        {
            // Never save in the middle of something: a docker request, a CorelDRAW dialog, a drag.
            // A skipped save simply happens at the next interval.
            if (_opening || _busy > 0 || !HostIdle()) return;
            // Nor while names are typed (the Text tool in hand, or text being edited; read here on the timer): a save then
            // disturbed the typing, and on granite drawings its gray-out / restore redraws too (2026-12-06). Tried again
            // every 30 seconds until the user leaves the Text tool, then the usual interval again.
            // Bugs batch 2026-12-07: the Text tool left picked for a long time kept the save waiting for good. Text being
            // edited in place still always waits; the Text tool in hand with nothing edited waits up to 5 minutes (from
            // the first look that found it so), then the save goes ahead. Unreadable: as before (not typing).
            bool textTool = false, editing = false;
            if (!WindowHooks.TextState(out textTool, out editing)) textTool = editing = false;
            bool wait;
            if (editing) { _textIdleSince = null; wait = true; }
            else if (textTool)
            {
                var now = DateTime.UtcNow;
                if (_textIdleSince == null) _textIdleSince = now;
                wait = now - _textIdleSince.Value < TextToolIdle;
            }
            else { _textIdleSince = null; wait = false; }
            if (wait)
            {
                if (!_typingSaid) { _typingSaid = true; Log.Write("autosave waits: names are being typed (Text tool); tried again in 30 seconds"); }
                if (_autosave != null && _autosave.Interval != TypingRetry && _autosaveEvery > TypingRetry) _autosave.Interval = TypingRetry;
                return;
            }
            if (textTool && _typingSaid) Log.Write("autosave: the Text tool has been in hand with nothing edited for 5 minutes; saving");
            _typingSaid = false;
            if (_autosave != null && _autosave.Interval != _autosaveEvery) _autosave.Interval = _autosaveEvery;
            try
            {
                var app = _corelApp as Application;
                if (app == null) return;
                foreach (Document d in app.Documents)
                {
                    try
                    {
                        var order = OrderOf(d);
                        if (order == null || !d.Dirty) continue;
                        // with the Text tool in hand, look once more right before each save: never save into an
                        // in-place text edit (or when that cannot be read)
                        if (textTool && (!WindowHooks.TextState(out _, out var editingNow) || editingNow))
                        {
                            _textIdleSince = null;
                            Log.Write("autosave waits: text is being edited");
                            // tried again in 30 seconds, as the wait above (review 2026-12-07: it was put off a whole interval)
                            _typingSaid = true;
                            if (_autosave != null && _autosaveEvery > TypingRetry) _autosave.Interval = TypingRetry;
                            return;
                        }
                        d.Save();
                        Log.Write("autosaved: " + d.FullFileName);
                        _onAutosaved?.Invoke(order, DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"));
                    }
                    catch (Exception ex) { Log.Write("autosave skipped a document: " + ex.Message); }
                }
            }
            catch (Exception ex) { Log.Write("autosave failed: " + ex.Message); }
        }

        /// <summary>The order whose artboard is the active CorelDRAW document, or null.</summary>
        public string ActiveOrderId()
        {
            try
            {
                var app = _corelApp as Application;
                return OrderOf(app?.ActiveDocument);
            }
            catch { return null; }
        }

        /// <summary>The order a document is the artboard of (read from where it is saved), or null.</summary>
        private static string OrderOf(Document doc)
        {
            try
            {
                if (doc == null) return null;
                return OrderOfFile(doc.FullFileName);
            }
            catch { return null; }
        }

        /// <summary>Calls back (with the order ID, or null) whenever a different artboard becomes the
        /// active document, so the docker can follow it. Dispose the result to stop (a newer docker took over):
        /// CorelDRAW's events are let go, so this service is no longer kept alive by them.</summary>
        public IDisposable Watch(Action<string> onActiveChanged, Action<Action> defer)
        {
            _defer = defer;
            var app = _corelApp as Application;
            if (app == null) return new Unwatch(null);
            _onActiveChanged = onActiveChanged;
            _lastActive = ActiveOrderId();
            var w = new Unwatch(app)
            {
                Activate = (d, win) => Check(),
                Open = (d, f) => Check(),
                AfterSave = (d, saveAs, f) => Check(),
                // A closing document is still the active one while these fire: look again afterwards.
                Close = d => CheckLater(),
                Deactivate = (d, win) => CheckLater(),
                Stopped = () => { _onActiveChanged = null; _defer = null; }
            };
            try
            {
                app.WindowActivate += w.Activate;
                app.DocumentOpen += w.Open;
                app.DocumentAfterSave += w.AfterSave;
                app.DocumentClose += w.Close;
                app.WindowDeactivate += w.Deactivate;
            }
            catch (Exception ex) { Log.Write("artboard watch failed: " + ex.Message); }
            return w;
        }

        // the CorelDRAW events of one Watch, taken off again on Dispose (each once; one that was never added is skipped)
        private sealed class Unwatch : IDisposable
        {
            private Application _app;
            public DIVGApplicationEvents_WindowActivateEventHandler Activate;
            public DIVGApplicationEvents_DocumentOpenEventHandler Open;
            public DIVGApplicationEvents_DocumentAfterSaveEventHandler AfterSave;
            public DIVGApplicationEvents_DocumentCloseEventHandler Close;
            public DIVGApplicationEvents_WindowDeactivateEventHandler Deactivate;
            public Action Stopped;

            public Unwatch(Application app) { _app = app; }

            public void Dispose()
            {
                var app = _app;
                if (app == null) return;
                _app = null;
                try { Stopped?.Invoke(); } catch { }
                try { app.WindowActivate -= Activate; } catch (Exception ex) { Log.Write("artboard watch not stopped: " + ex.Message); }
                try { app.DocumentOpen -= Open; } catch { }
                try { app.DocumentAfterSave -= AfterSave; } catch { }
                try { app.DocumentClose -= Close; } catch { }
                try { app.WindowDeactivate -= Deactivate; } catch { }
            }
        }

        private void CheckLater()
        {
            if (_defer != null) _defer(Check); else Check();
        }

        private void Check()
        {
            if (_opening) return;
            try
            {
                var now = ActiveOrderId();
                if (now == _lastActive) return;
                _lastActive = now;
                _onActiveChanged?.Invoke(now);
            }
            catch (Exception ex) { Log.Write("artboard check failed: " + ex.Message); }
        }

        private Application App()
        {
            var app = _corelApp as Application;
            if (app == null) throw new InvalidOperationException("CorelDRAW is not available to the DeepCarve Orders docker.");
            return app;
        }
    }
}
