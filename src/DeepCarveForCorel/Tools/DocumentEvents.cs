using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// CorelDRAW's document events, once per CorelDRAW, for the design tools' automatic behaviour.
    /// Every event passes THE DOCUMENT IT IS ABOUT: a handler must work on that document, never on
    /// the active one (saving a background drawing, or Save All, must not touch the drawing on screen).
    /// A handler that throws is logged and does not stop the others.
    /// </summary>
    public static class DocumentEvents
    {
        /// <summary>A new drawing was made.</summary>
        public static event Action<Document> Created;
        /// <summary>A drawing was opened from this file.</summary>
        public static event Action<Document, string> Opened;
        /// <summary>A drawing is about to be saved to this file.</summary>
        public static event Action<Document, string> BeforeSave;
        /// <summary>A drawing was saved to this file.</summary>
        public static event Action<Document, string> AfterSave;
        /// <summary>A drawing is closing.</summary>
        public static event Action<Document> Closing;
        /// <summary>The selection changed (in the active drawing).</summary>
        public static event Action SelectionChanged;
        /// <summary>A drawing's window came to the front (it is now the active drawing).</summary>
        public static event Action<Document> Activated;
        /// <summary>
        /// A shape of this drawing was moved (dragged, nudged, Undo/Redo too). CorelDRAW raises it once per
        /// shape, when the move is done; not while DeepCarve's own tools work (they turn events off).
        /// </summary>
        public static event Action<Document, Shape> ShapeMoved;
        /// <summary>A shape of this drawing was resized, rotated, skewed or flipped (per shape, when done).</summary>
        public static event Action<Document, Shape> ShapeTransformed;
        /// <summary>A shape was made in this drawing (drawn, pasted, duplicated, Undo of a delete...); not by DeepCarve's own tools.</summary>
        public static event Action<Document, Shape> ShapeCreated;
        /// <summary>Shapes of this drawing were deleted (or cut, or taken away by Undo); the number deleted.</summary>
        public static event Action<Document, int> ShapesDeleted;
        /// <summary>A page of this drawing became the active page (the user switched pages; not while DeepCarve's own tools work).</summary>
        public static event Action<Document, Page> PageActivated;
        /// <summary>A DeepCarve tool has just finished its work on this drawing. Raised by <see cref="ToolFinishedNow"/>,
        /// which <see cref="ToolKit.Run"/> calls when it ends (CorelDRAW's own events are off while a tool works).</summary>
        public static event Action<Document> ToolFinished;
        /// <summary>A shape's fill, outline, text or other property changed (also from CorelDRAW's Property Bar).</summary>
        public static event Action<Document, Shape, cdrShapeChangeScope> ShapeChanged;
        /// <summary>A page changed (its size or orientation).</summary>
        public static event Action<Document, Page> PageChanged;

        /// <summary>Tells the automatic behaviour (granite pieces) that a DeepCarve tool changed this drawing.</summary>
        public static void ToolFinishedNow(Document d) => Raise("tool finished", ToolFinished, d, null);

        private static bool _started;

        // the per-drawing subscriptions, to take them off when the drawing closes
        private sealed class Hooked
        {
            public Document Doc;
            public DIVGDocumentEvents_ShapeMoveEventHandler Move;
            public DIVGDocumentEvents_ShapeTransformEventHandler Transform;
            public DIVGDocumentEvents_ShapeCreateEventHandler Create;
            public DIVGDocumentEvents_ShapeDeleteEventHandler Delete;
            public DIVGDocumentEvents_PageActivateEventHandler PageActivate;
            public DIVGDocumentEvents_ShapeChangeEventHandler Change;
            public DIVGDocumentEvents_PageChangeEventHandler Page;
        }
        private static readonly List<Hooked> _hooked = new List<Hooked>();

        internal static void Start(Application app)
        {
            if (_started || app == null) return;
            _started = true;
            try
            {
                app.DocumentNew += (d, fromTemplate, template, graphics) => { Hook(d); Raise("new", Created, d, null); };
                app.DocumentOpen += (d, file) => { Hook(d); Raise("open", Opened, d, file); };
                app.DocumentBeforeSave += (d, saveAs, file) => Raise("before save", BeforeSave, d, file);
                app.DocumentAfterSave += (d, saveAs, file) => Raise("after save", AfterSave, d, file);
                app.DocumentClose += d => { Raise("close", Closing, d, null); Unhook(d); };
                app.SelectionChange += () => Raise("selection", SelectionChanged, null, null);
                app.WindowActivate += (d, w) => Raise("activate", Activated, d, null);
                Log.Write("tools: document events on");
            }
            catch (Exception ex) { Log.Write("tools: document events not on: " + ex.Message); }

            // the drawings already open when the add-on started
            try { foreach (Document d in app.Documents) Hook(d); }
            catch (Exception ex) { Log.Write("tools: open drawings not watched: " + ex.Message); }

            // the automatic behaviour runs whether or not the DeepCarve Tools toolbar is shown
            try { Pieces.Start(); }
            catch (Exception ex) { Log.Write("tools: granite pieces not watched: " + ex.Message); }

            // the Shape Builder's face pages and their stone: linked again when the user switches pages
            try { DeepCarve.Corel.ShapeBuilder.SbLinks.Start(); }
            catch (Exception ex) { Log.Write("tools: face page links not watched: " + ex.Message); }

            // owner, 2026-12-09: the Shape Builder project is kept in the drawing again at Save when it changed (SbProject)
            try { DeepCarve.Corel.ShapeBuilder.SbProject.Start(); }
            catch (Exception ex) { Log.Write("tools: shape builder project not kept at save: " + ex.Message); }
        }

        /// <summary>True when these are the same drawing (COM wrappers of one drawing are normally the same object).</summary>
        public static bool Same(Document a, Document b)
        {
            if (a == null || b == null) return false;
            if (ReferenceEquals(a, b)) return true;
            try
            {
                var ua = System.Runtime.InteropServices.Marshal.GetIUnknownForObject(a);
                var ub = System.Runtime.InteropServices.Marshal.GetIUnknownForObject(b);
                try { return ua == ub; }
                finally { System.Runtime.InteropServices.Marshal.Release(ua); System.Runtime.InteropServices.Marshal.Release(ub); }
            }
            catch { return false; }
        }

        private static void Hook(Document d)
        {
            if (d == null) return;
            try
            {
                lock (_hooked) { foreach (var h in _hooked) if (Same(h.Doc, d)) return; }
                var hk = new Hooked { Doc = d };
                hk.Move = s => RaiseShape("shape move", ShapeMoved, d, s);
                hk.Transform = s => RaiseShape("shape transform", ShapeTransformed, d, s);
                hk.Create = s => RaiseShape("shape create", ShapeCreated, d, s);
                hk.Delete = n =>
                {
                    var ev = ShapesDeleted;
                    if (ev == null) return;
                    foreach (var h in ev.GetInvocationList())
                    {
                        try { ((Action<Document, int>)h)(d, n); }
                        catch (Exception ex) { Log.Write("tools: shape delete event failed: " + ex.Message); }
                    }
                };
                d.ShapeMove += hk.Move;
                d.ShapeTransform += hk.Transform;
                d.ShapeCreate += hk.Create;
                d.ShapeDelete += hk.Delete;
                try
                {
                    hk.PageActivate = p =>
                    {
                        var ev = PageActivated;
                        if (ev == null) return;
                        foreach (var h in ev.GetInvocationList())
                        {
                            try { ((Action<Document, Page>)h)(d, p); }
                            catch (Exception ex) { Log.Write("tools: page activate event failed: " + ex.Message); }
                        }
                    };
                    d.PageActivate += hk.PageActivate;
                }
                catch (Exception ex) { hk.PageActivate = null; Log.Write("tools: drawing not watched for page switches: " + ex.Message); }
                // fill, outline, font and text changes (also from CorelDRAW's Property Bar) and page size changes
                try
                {
                    hk.Change = (s, scope) =>
                    {
                        var ev = ShapeChanged;
                        if (ev == null) return;
                        foreach (var h in ev.GetInvocationList())
                        {
                            try { ((Action<Document, Shape, cdrShapeChangeScope>)h)(d, s, scope); }
                            catch (Exception ex) { Log.Write("tools: shape change event failed: " + ex.Message); }
                        }
                    };
                    d.ShapeChange += hk.Change;
                }
                catch (Exception ex) { hk.Change = null; Log.Write("tools: drawing not watched for shape changes: " + ex.Message); }
                try
                {
                    hk.Page = p =>
                    {
                        var ev = PageChanged;
                        if (ev == null) return;
                        foreach (var h in ev.GetInvocationList())
                        {
                            try { ((Action<Document, Page>)h)(d, p); }
                            catch (Exception ex) { Log.Write("tools: page change event failed: " + ex.Message); }
                        }
                    };
                    d.PageChange += hk.Page;
                }
                catch (Exception ex) { hk.Page = null; Log.Write("tools: drawing not watched for page changes: " + ex.Message); }
                lock (_hooked) _hooked.Add(hk);
            }
            catch (Exception ex) { Log.Write("tools: drawing not watched for moves: " + ex.Message); }
        }

        private static void Unhook(Document d)
        {
            if (d == null) return;
            Hooked found = null;
            lock (_hooked)
            {
                foreach (var h in _hooked) if (Same(h.Doc, d)) { found = h; break; }
                if (found != null) _hooked.Remove(found);
            }
            if (found == null) return;
            try { found.Doc.ShapeMove -= found.Move; } catch { }
            try { found.Doc.ShapeTransform -= found.Transform; } catch { }
            try { found.Doc.ShapeCreate -= found.Create; } catch { }
            try { found.Doc.ShapeDelete -= found.Delete; } catch { }
            try { if (found.PageActivate != null) found.Doc.PageActivate -= found.PageActivate; } catch { }
            try { if (found.Change != null) found.Doc.ShapeChange -= found.Change; } catch { }
            try { if (found.Page != null) found.Doc.PageChange -= found.Page; } catch { }
        }

        private static void RaiseShape(string what, Action<Document, Shape> ev, Document d, Shape s)
        {
            if (ev == null) return;
            foreach (var h in ev.GetInvocationList())
            {
                try { ((Action<Document, Shape>)h)(d, s); }
                catch (Exception ex) { Log.Write("tools: " + what + " event failed: " + ex.Message); }
            }
        }

        // each handler on its own: one that fails does not stop the others
        private static void Raise(string what, Delegate ev, Document d, string file)
        {
            if (ev == null) return;
            foreach (var h in ev.GetInvocationList())
            {
                try
                {
                    if (h is Action<Document, string> a2) a2(d, file);
                    else if (h is Action<Document> a1) a1(d);
                    else if (h is Action a0) a0();
                }
                catch (Exception ex) { Log.Write("tools: " + what + " event failed: " + ex.Message); }
            }
        }
    }
}
