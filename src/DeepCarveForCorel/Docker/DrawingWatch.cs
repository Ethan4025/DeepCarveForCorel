using System;
using System.Windows.Threading;
using CDoc = Corel.Interop.VGCore.Document;
using CShape = Corel.Interop.VGCore.Shape;
using CPage = Corel.Interop.VGCore.Page;
using CScope = Corel.Interop.VGCore.cdrShapeChangeScope;
using CTools = Corel.Interop.VGCore.cdrTools;
using DeepCarve.Corel.Proof3D;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel
{
    /// <summary>
    /// Hears the drawing's edits for a docker that shows the stone's face designs in 3D, and some time after the last one
    /// (when nothing is at work) calls <c>changed</c> once. Moved out of Proof3DDocker (round 14) so the Shape Builder's own
    /// 3D view uses the same rules (owner, 2026-12-08: "I did link it and the text is still not showing up on the 3D
    /// model"; the builder's 3D view now shows the face pages' designs by itself). Nothing of the drawing is read here:
    /// CorelDRAW's events are only noted, and the timer asks <see cref="ChangeReady"/> before calling.
    /// </summary>
    internal sealed class DrawingWatch
    {
        /// <summary>
        /// How long after the last edit the docker is told (longer than the face links' own wait, SbLinks LiveMs, so a
        /// linked face is copied to its page before its design is read). Owner, 2026-12-09 ("it takes a little while for it to
        /// update"): 600 ms (1800 before).
        /// </summary>
        internal const int ChangeMs = 600;
        // the late events of our own face link copy (they come after SbLinks.Busy is let go) are not the owner's edit
        internal const int CopyEchoMs = 300;
        // after one of our own exports, its late echoes are not taken for an edit
        internal const int QuietMs = 1500;
        // a wait (mouse down, another tool at work ...) is given up after this many ticks (about 15 minutes)
        private const int MaxChangeWaits = 500;

        private readonly Dispatcher _dispatcher;
        private readonly Func<bool> _ready;
        private readonly Action _changed;
        private readonly string _who;
        private bool _listening;
        private DispatcherTimer _timer;
        private CDoc _doc;
        private int _waits;

        /// <summary>Environment.TickCount of the last edit heard by any DrawingWatch (0: none yet; our own exports and
        /// Shape Builder actions are not edits). The face pictures wait 1500 ms after it (crash review 2026-12-09,
        /// Proof3DSteps.RunGate).</summary>
        internal static int LastEditTick;

        /// <summary>Owner, 2026-12-10: a change CorelDRAW raised no event for was found just now (SbLinks' check, a text's
        /// font, fill or size): it counts as the last edit from here on, so the 3D view's "ms after the change was seen"
        /// starts at the moment it was found.</summary>
        internal static void ChangeSeen()
        {
            var t = Environment.TickCount;
            LastEditTick = t == 0 ? 1 : t;
        }

        /// <summary>Owner, 2026-12-10: every listening DrawingWatch is told this drawing changed without an event of
        /// CorelDRAW's (after the check's own link); each tells its docker ChangeMs later, as after an edit.</summary>
        internal static event Action<CDoc> Poked;
        internal static void Poke(CDoc d)
        {
            var ev = Poked;
            if (ev == null || d == null) return;
            foreach (var h in ev.GetInvocationList())
            {
                try { ((Action<CDoc>)h)(d); }
                catch (Exception ex) { Log.Write("drawing watch: a change was not passed on: " + ex.Message); }
            }
        }

        /// <param name="dispatcher">the docker's own dispatcher (the timer runs there)</param>
        /// <param name="ready">whether the docker's page can be told now (else the wait ends quietly)</param>
        /// <param name="changed">called on the docker's thread when the drawing changed and nothing is at work</param>
        /// <param name="who">the docker's name for the log</param>
        public DrawingWatch(Dispatcher dispatcher, Func<bool> ready, Action changed, string who)
        {
            _dispatcher = dispatcher;
            _ready = ready ?? (() => true);
            _changed = changed;
            _who = who ?? "docker";
        }

        public bool Listening => _listening;

        /// <summary>Whether an event this many ms after the last face link copy is that copy's late echo (pure).</summary>
        internal static bool CopyEcho(int msSinceCopy) => msSinceCopy >= 0 && msSinceCopy < CopyEchoMs;

        /// <summary>
        /// Whether the docker is told "changed" now (pure; Proof3DSelfTest): it waits while a Shape Builder action or a face
        /// link runs (busy), while our own face pictures are being made or have just been made (exporting, quiet), and
        /// whenever an automatic face link would wait (SbLinks.LiveReady: mouse down, text being typed or the Text tool in
        /// hand, CorelDRAW's events off, another drawing in front). It is never skipped: every drawing may show stones.
        /// </summary>
        internal static SbLinks.Live ChangeReady(bool busy, bool exporting, bool quiet, bool mouseDown, bool editingText, bool eventsOn, bool inFront, bool textTool)
        {
            if (exporting || quiet) return SbLinks.Live.Wait;
            return SbLinks.LiveReady(busy, true, mouseDown, editingText, eventsOn, false, inFront, textTool);
        }

        public void Listen(bool on)
        {
            if (on == _listening) return;
            _listening = on;
            try
            {
                if (on)
                {
                    DocumentEvents.ShapeCreated += OnShape;
                    DocumentEvents.ShapeChanged += OnShapeChanged;
                    DocumentEvents.ShapesDeleted += OnDeleted;
                    DocumentEvents.ShapeMoved += OnShape;
                    DocumentEvents.ShapeTransformed += OnShape;
                    DocumentEvents.ToolFinished += OnDoc;
                    DocumentEvents.Activated += OnDoc;
                    DocumentEvents.PageActivated += OnPage;
                    Poked += Arm;
                }
                else
                {
                    DocumentEvents.ShapeCreated -= OnShape;
                    DocumentEvents.ShapeChanged -= OnShapeChanged;
                    DocumentEvents.ShapesDeleted -= OnDeleted;
                    DocumentEvents.ShapeMoved -= OnShape;
                    DocumentEvents.ShapeTransformed -= OnShape;
                    DocumentEvents.ToolFinished -= OnDoc;
                    DocumentEvents.Activated -= OnDoc;
                    DocumentEvents.PageActivated -= OnPage;
                    Poked -= Arm;
                    try { _timer?.Stop(); } catch { }
                    _doc = null;
                }
            }
            catch (Exception ex) { Log.Write(_who + ": the drawing's edits are not heard: " + ex.Message); }
        }

        private void OnShape(CDoc d, CShape s) => OnEdit(d);
        private void OnShapeChanged(CDoc d, CShape s, CScope scope) => OnEdit(d);
        private void OnDeleted(CDoc d, int n) => OnEdit(d);
        private void OnDoc(CDoc d) => OnEdit(d);
        private void OnPage(CDoc d, CPage p) => OnEdit(d);

        // an edit: only noted (CorelDRAW's event; nothing of the drawing is read here), the docker is told on the timer
        private void OnEdit(CDoc d)
        {
            if (!_listening || d == null || SbLinks.Busy || Proof3DArt.Exporting) return;
            // round 14 review: an event that arrives just after one of our own exports is its late echo (the export
            // switches pages and documents), not the owner's edit; it must not start the timer again
            if (Proof3DArt.ExportEnded != 0 && unchecked(Environment.TickCount - Proof3DArt.ExportEnded) < QuietMs) return;
            // owner, 2026-12-09: nor the late echo of a face link copy just made (it held the 3D view back by its own wait)
            // review 2026-12-09: such an event only does not count as the owner's edit (LastEditTick); it still starts the
            // timer, so an edit made within that window, and the copy itself, always reach the 3D view
            if (!CopyEcho(Proof3DSteps.Since(SbLinks.LastCopyTick)))
            {
                LastEditTick = Environment.TickCount;
                if (LastEditTick == 0) LastEditTick = 1;
            }
            Arm(d);
        }

        // the docker is told ChangeMs after the last news of this drawing (an edit, or the check's Poke)
        private void Arm(CDoc d)
        {
            if (!_listening || d == null) return;
            try
            {
                _dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (!_listening) return;
                        _doc = d;
                        _waits = 0;
                        if (_timer == null)
                        {
                            _timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromMilliseconds(ChangeMs) };
                            _timer.Tick += (o, e) => Tick();
                        }
                        _timer.Stop();
                        _timer.Start();
                    }
                    catch (Exception ex) { Log.Write(_who + ": an edit was not noted: " + ex.Message); }
                }));
            }
            catch { }
        }

        private void Tick()
        {
            var d = _doc;
            bool ready = false;
            try { ready = _ready(); } catch { }
            if (d == null || !_listening || !ready) { _timer?.Stop(); return; }
            bool eventsOn = false, inFront = false, editing = false, textTool = false;
            var app = ToolKit.App;
            if (app != null)
            {
                try { eventsOn = app.EventsEnabled && !app.Optimization && !ToolKit.Running && !ToolCatalog.Active; } catch { }
                try { inFront = DocumentEvents.Same(app.ActiveDocument, d); } catch { }
                if (inFront)
                {
                    // text that cannot be read counts as text being typed (wait), as for the face links
                    try { textTool = app.ActiveTool == CTools.cdrToolDrawText; } catch { editing = true; }
                    try { editing = editing || d.SelectionInfo.IsEditingText; } catch { editing = true; }
                }
            }
            bool quiet = unchecked(Environment.TickCount - Proof3DArt.ExportEnded) < QuietMs && Proof3DArt.ExportEnded != 0;
            var r = ChangeReady(SbLinks.Busy, Proof3DArt.Exporting, quiet, MouseDown(), editing, eventsOn, inFront, textTool);
            if (r == SbLinks.Live.Wait)
            {
                if (++_waits > MaxChangeWaits) { _timer.Stop(); _doc = null; }
                return;   // the timer ticks again
            }
            _timer.Stop();
            _doc = null;
            if (r == SbLinks.Live.Go)
            {
                try { _changed?.Invoke(); }
                catch (Exception ex) { Log.Write(_who + ": the drawing's change was not passed on: " + ex.Message); }
            }
        }

        /// <summary>
        /// round 14 review: whether the owner is at work in this drawing right now (a mouse button down, text being typed or
        /// the Text tool in hand): the same checks the timer makes (<see cref="ChangeReady"/>). An automatic face picture
        /// export is refused meanwhile, as making the pictures switches documents and pages.
        /// </summary>
        internal static bool OwnerAtWork(CDoc d)
        {
            bool editing = false, textTool = false;
            var app = ToolKit.App;
            if (app != null && d != null)
            {
                // text that cannot be read counts as text being typed, as in Tick
                try { textTool = app.ActiveTool == CTools.cdrToolDrawText; } catch { editing = true; }
                try { editing = editing || d.SelectionInfo.IsEditingText; } catch { editing = true; }
            }
            return ChangeReady(false, false, false, MouseDown(), editing, true, true, textTool) == SbLinks.Live.Wait;
        }

        /// <summary>
        /// owner, 2026-12-09 (review of "the engraving does not show ... and NO yellow note"): why the Shape Builder's face
        /// pictures wait right now, or null to read them now. Pure (SbLinksSelfTest). Text being typed or a mouse button down
        /// always waits (making the pictures switches documents, which would end the edit). The Text tool in hand with nothing
        /// edited waits only for an automatic look; the user's own request (switch to 3D, Update) reads anyway.
        /// "typing", "mouse", "tool".
        /// </summary>
        internal static string ArtWait(bool mouseDown, bool editingText, bool textTool, bool user)
        {
            if (editingText) return "typing";
            if (mouseDown) return "mouse";
            if (textTool && !user) return "tool";
            return null;
        }

        /// <summary><see cref="ArtWait"/> for this drawing now (the same reads as <see cref="OwnerAtWork"/>).</summary>
        internal static string ArtWaitNow(CDoc d, bool user)
        {
            bool editing = false, textTool = false;
            var app = ToolKit.App;
            if (app != null && d != null)
            {
                try { textTool = app.ActiveTool == CTools.cdrToolDrawText; } catch { editing = true; }
                try { editing = editing || d.SelectionInfo.IsEditingText; } catch { editing = true; }
            }
            return ArtWait(MouseDown(), editing, textTool, user);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        internal static bool MouseDown()
        {
            try { return (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0; } catch { return false; }
        }
    }
}
