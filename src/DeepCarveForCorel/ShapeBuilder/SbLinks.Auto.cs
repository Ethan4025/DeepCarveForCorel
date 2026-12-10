using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    // The automatic link (page switch, and after an edit). Part of SbLinks (SbLinks.cs holds the links, the designs and the fingerprints).
    internal static partial class SbLinks
    {
        // ------------------------------------------------------------------ the automatic sync (page switch, and after an edit)
        // Before 2026-12-06 only a page switch linked: a name typed on a face page while the stone's page was also on screen
        // (multipage view, a second window), or with no switch afterwards, never reached the stone, and a sync that failed or
        // was put off (another tool at work) said nothing and was not tried again. Now, besides the page switch, every edit
        // on a drawing with linked faces (a shape drawn, typed, pasted, moved, resized, changed or deleted, and a DeepCarve
        // tool's own work, which CorelDRAW raises no events for) links about a second later. The events only note the drawing
        // (no shape is read inside CorelDRAW's event); the look and the link run on the dispatcher, and wait while the mouse
        // button is down, while the Text tool is in hand or text is being edited, while another DeepCarve tool is at work, or
        // while another drawing is in front. Undo / Redo by key (Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z) is never linked right away:
        // linking then would make an undo step and lose Redo (the next page switch links, as before).
        // 2026-12-06: the wait for typing only looked at "text being edited", which is false between two names while the
        // Text tool is still in hand; the link then ran, replaced the linked copies and disturbed the typing (the typed text
        // was left highlighted and the next keys typed over it). Now the Text tool in hand is a wait too, after an edit and
        // after a page switch; the timers keep looking (every 0.9 s / 0.4 s) and link once the user picks another tool, and
        // a wait for typing never gives up.

        private static bool _started;
        private static DispatcherTimer _timer;
        private static Document _pendingDoc;
        private static Page _left;
        private static bool _pendingSwitch;
        // an edit was made after the page switch waiting for its link (on the page now in front): that page, edited last,
        // wins when both sides of a face changed (set in OnEdit, nothing read there). Not by CorelDRAW's events in the
        // first moments after the switch (EchoMs: the switch itself may end a text edit on the page left and raise a
        // change for it), nor by a DeepCarve tool's end (ToolFinished: it may be an automatic run, not the user's edit)
        private static bool _editedSinceSwitch;
        private static int _switchAt;
        private const int EchoMs = 300;
        private static int _pageWaits;
        private static bool _typingUnreadSaid;
        private static Page _lastPage;
        private static Document _lastDoc;
        private static DispatcherTimer _liveTimer;
        private static Document _liveDoc;
        private static bool _liveUndo;
        private static int _liveWaits;
        private static int _retries;
        // owner, 2026-12-09 ("it takes a little while for it to update"): 400 ms after the last edit (900 before)
        internal const int LiveMs = 400;
        private const int PageMs = 400;
        // a wait (mouse down, another tool, another drawing in front) is given up after this many ticks (about 15 minutes);
        // the next edit or page switch starts again. A wait only for typing (Text tool in hand, text being edited) is not
        // counted: it lasts until the user leaves the Text tool (WaitCounts)
        private const int MaxWaits = 1000;
        /// <summary>True while a Shape Builder action runs (its own page switches and edits never set off a sync).</summary>
        internal static bool Busy;

        /// <summary>Environment.TickCount when the last face link copy ended (0: none yet; set by Sync when it copied, and
        /// after each automatic link). An automatic 3D refresh waits Proof3DSteps.LinkQuietMs after it (crash review 2026-12-09,
        /// Proof3DSteps.RunGate).</summary>
        internal static int LastCopyTick;

        /// <summary>What an automatic link does now (pure; FaceLinksSelfTest).</summary>
        internal enum Live { Skip, Wait, Go }

        /// <summary>
        /// Whether an automatic link runs now (pure; FaceLinksSelfTest): never for a drawing with no linked faces, nor right
        /// after Undo / Redo by key; it waits while a Shape Builder action runs, while CorelDRAW's events are off (another
        /// DeepCarve tool at work), while the drawing is not the one in front, while the mouse button is down, while text is
        /// being edited and while the Text tool is in hand (between two names nothing is being edited, but a link then
        /// replaced the copies and disturbed the typing, 2026-12-06). editingText is also true when neither could be read.
        /// </summary>
        internal static Live LiveReady(bool busy, bool linked, bool mouseDown, bool editingText, bool eventsOn, bool undoKeys = false, bool inFront = true, bool textTool = false)
        {
            if (!linked || undoKeys) return Live.Skip;
            if (busy || !eventsOn || !inFront || mouseDown || editingText || textTool) return Live.Wait;
            return Live.Go;
        }

        /// <summary>
        /// Whether one more tick of a wait counts toward giving up (MaxWaits) (pure; FaceLinksSelfTest): not when the only
        /// reason to wait is typing (the Text tool in hand or text being edited), which waits as long as it takes; yes for
        /// every other wait, and when the tool or the text editing could not be read (unread).
        /// </summary>
        internal static bool WaitCounts(bool busy, bool mouseDown, bool eventsOn, bool inFront, bool typing, bool unread)
            => unread || busy || mouseDown || !eventsOn || !inFront || !typing;

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        private static bool Down(int vk) { try { return (GetAsyncKeyState(vk) & 0x8000) != 0; } catch { return false; } }
        private static bool MouseDown() => Down(0x01) || Down(0x02);
        // Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z: read while CorelDRAW raises the Undo's events (the keys are still down then)
        private static bool UndoKeysDown() => Down(0x11) && (Down(0x5A) || Down(0x59));

        // CorelDRAW's Redo command, found once on its menu bar by its caption (Edit > Redo; English captions), and whether
        // its state was seen to be wrong (RedoWaiting is then always false). Read on the dispatcher, never in an event.
        private const string MenuBarGuid = "f3016f3c-2847-4557-b61a-a2d05319cf18";   // CorelDRAW's menu bar (tools\make-workspace.ps1)
        private static string _redoGuid;
        private static bool _redoLooked, _redoUntrusted;

        /// <summary>True when CorelDRAW's Redo can be clicked now (the last thing done was an Undo). False when it cannot be
        /// read, was not found, or was seen to be wrong.</summary>
        private static bool RedoWaiting()
        {
            if (_redoUntrusted) return false;
            try
            {
                var auto = ToolKit.App?.FrameWork?.Automation;
                if (auto == null) return false;
                if (!_redoLooked)
                {
                    _redoLooked = true;
                    _redoGuid = FindMenuItem(auto, MenuBarGuid, "Redo", 0);
                    Log.Write(_redoGuid == null ? "shape builder: CorelDRAW's Redo was not found on its menu; Undo from the Edit menu is linked like an edit"
                                                : "shape builder: CorelDRAW's Redo found on its menu");
                }
                return _redoGuid != null && auto.IsEnabled(_redoGuid);
            }
            catch (Exception ex)
            {
                _redoUntrusted = true;
                Log.Write("shape builder: CorelDRAW's Redo state not read (the Edit menu Undo check is off): " + ex.Message);
                return false;
            }
        }

        // after one of our own links Redo cannot be clicked: checked once CorelDRAW is idle; two wrong readings in a row
        // (two links) turn the Edit menu check off for this session
        private static int _redoWrong;

        private static void CheckRedoLater()
        {
            try
            {
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    try
                    {
                        if (_redoUntrusted || _redoGuid == null || Busy) return;
                        if (!RedoWaiting()) { _redoWrong = 0; return; }
                        if (++_redoWrong < 2) { Log.Write("shape builder: CorelDRAW's Redo still looked available after a link (once)"); return; }
                        _redoUntrusted = true;
                        Log.Write("shape builder: CorelDRAW's Redo still looked available after two links in a row; the Edit menu Undo check is off");
                    }
                    catch (Exception ex) { Log.Write("shape builder: Redo state after a link not checked: " + ex.Message); }
                }));
            }
            catch (Exception ex) { Log.Write("shape builder: Redo state after a link not checked: " + ex.Message); }
        }

        // an item of a command bar (and its sub-bars, two deep) whose caption starts with this word ("&Redo\tCtrl+Shift+Z")
        private static string FindMenuItem(ICUIAutomation auto, string bar, string word, int depth)
        {
            int n;
            try { n = auto.GetNumItemsOnBar(bar); } catch { return null; }
            for (int i = 0; i <= n; i++)
            {
                string guid;
                bool sub;
                try { guid = auto.GetItem(bar, i, out sub); } catch { continue; }
                if (string.IsNullOrEmpty(guid)) continue;
                string caption = null;
                try { caption = auto.GetCaptionText(guid); } catch { }
                var plain = (caption ?? "").Replace("&", "").Trim();
                if (plain.StartsWith(word, StringComparison.OrdinalIgnoreCase)
                    && (plain.Length == word.Length || !char.IsLetter(plain[word.Length]))) return guid;
                if (!sub || depth >= 2) continue;
                string subBar;
                try { if (!auto.GetSubBar(guid, out subBar)) subBar = null; } catch { subBar = null; }
                if (string.IsNullOrEmpty(subBar)) continue;
                var found = FindMenuItem(auto, subBar, word, depth + 1);
                if (found != null) return found;
            }
            return null;
        }

        // another DeepCarve tool is at work: inside its ToolKit.Run, or anywhere from its start to its end (also while it
        // waits for clicks on the drawing or shows a dialog, with CorelDRAW's events on: ToolCatalog.Active). A link then
        // would replace linked copies the tool may still hold and put an undo step in the middle of the tool's work (the
        // DeepCarve window waits for the same, WindowHooks.ToolRunning)
        private static bool ToolAtWork() => ToolKit.Running || ToolCatalog.Active;

        // the drawing's state for an automatic link, read on the dispatcher (never inside a CorelDRAW event). counts: a wait
        // counts toward giving up (WaitCounts). The Text tool and text editing that cannot be read count as typing (wait).
        // toolWaits: the Text tool in hand is a wait (after an edit and after a page switch: a link 0.4 s after a switch
        // made with the Text tool in hand ran between two names, as in the bug of 2026-12-06)
        private static Live Ready(Document d, bool undoKeys, bool toolWaits, out bool counts)
        {
            bool linked = false, eventsOn = false, inFront = false, editing = false, textTool = false, unread = false;
            try { linked = ToolKit.GetDocTag(d, DocTag) == "1"; } catch { }
            var app = ToolKit.App;
            if (app != null)
            {
                try { eventsOn = app.EventsEnabled && !app.Optimization && !ToolAtWork(); } catch { }
                try { inFront = DocumentEvents.Same(app.ActiveDocument, d); } catch { }
            }
            if (linked && inFront)
            {
                string why = null;
                if (toolWaits)
                {
                    try { textTool = app.ActiveTool == cdrTools.cdrToolDrawText; }
                    catch (Exception ex) { unread = true; why = "the tool in hand: " + ex.Message; }
                }
                try { editing = d.SelectionInfo.IsEditingText; }
                catch (Exception ex) { unread = true; why = (why == null ? "" : why + "; ") + "text editing: " + ex.Message; }
                if (unread && !_typingUnreadSaid)
                {
                    _typingUnreadSaid = true;
                    Log.Write("shape builder: face links wait: could not read " + why);
                }
                else if (!unread) _typingUnreadSaid = false;
            }
            bool mouse = MouseDown();
            var r = LiveReady(Busy, linked, mouse, editing || unread, eventsOn, undoKeys, inFront, textTool);
            counts = WaitCounts(Busy, mouse, eventsOn, inFront, textTool || editing, unread);
            return r;
        }

        /// <summary>Starts the automatic sync (once). Called when CorelDRAW's document events start.</summary>
        internal static void Start()
        {
            if (_started) return;
            _started = true;
            DocumentEvents.PageActivated += OnPage;
            DocumentEvents.ShapeCreated += (d, s) => OnEdit(d);
            DocumentEvents.ShapeChanged += (d, s, scope) => OnEdit(d);
            DocumentEvents.ShapesDeleted += (d, n) => OnEdit(d);
            DocumentEvents.ShapeMoved += (d, s) => OnEdit(d);
            DocumentEvents.ShapeTransformed += (d, s) => OnEdit(d);
            DocumentEvents.Closing += d =>
            {
                if (_pendingDoc != null && DocumentEvents.Same(_pendingDoc, d)) { _pendingDoc = null; _left = null; _pendingSwitch = false; _editedSinceSwitch = false; _pageWaits = 0; }
                if (_lastDoc != null && DocumentEvents.Same(_lastDoc, d)) { _lastDoc = null; _lastPage = null; }
                if (_liveDoc != null && DocumentEvents.Same(_liveDoc, d)) { _liveDoc = null; _liveUndo = false; _liveWaits = 0; try { _liveTimer?.Stop(); } catch { } }
            };
            // a tool's own page changes are made with events off: the page in front when it ends is where the user is. Its
            // other changes raise no events either (a name put on a face page by a lettering tool): they link like an edit
            // (not the Shape Builder's own actions, Busy, which link inside their own step)
            DocumentEvents.ToolFinished += d =>
            {
                try { if (d != null) { var p = d.ActivePage; _lastDoc = d; _lastPage = p; } } catch { }
                if (!Busy) OnEdit(d, true);
            };
        }

        // an edit: only noted here (CorelDRAW's event; nothing of the drawing is read), the link runs on the timer
        private static void OnEdit(Document d, bool toolEnd = false, bool retry = false)
        {
            // crash review 2026-12-09 (0.1.5): never news of the 3D face pictures' own temporary documents and page switches
            if (Busy || d == null || (!retry && Proof3D.Proof3DArt.Exporting)) return;
            try
            {
                // owner, 2026-12-10: a real edit was heard (not our own copy's late echo): the check may look again
                if (!retry && !DrawingWatch.CopyEcho(Proof3D.Proof3DSteps.Since(LastCopyTick))) PollHeard();
                bool undoKeys = UndoKeysDown();
                if (_liveDoc != null && !DocumentEvents.Same(_liveDoc, d)) _liveUndo = false;
                if (undoKeys) _liveUndo = true;
                // made after a page switch whose link has not run yet: the page in front was edited last (PageTick). Not a
                // DeepCarve tool's end, nor an event right after the switch (its own echo; see _editedSinceSwitch)
                if (!toolEnd && _pendingSwitch && _pendingDoc != null && DocumentEvents.Same(_pendingDoc, d)
                    && unchecked(Environment.TickCount - _switchAt) > EchoMs) _editedSinceSwitch = true;
                _liveDoc = d;
                _liveWaits = 0;
                if (_liveTimer == null)
                {
                    _liveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(LiveMs) };
                    _liveTimer.Tick += (o, e) => LiveTick();
                }
                _liveTimer.Stop();
                _liveTimer.Start();
            }
            catch (Exception ex) { Log.Write("shape builder: an edit was not noted for the face links: " + ex.Message); }
        }

        private static void LiveTick()
        {
            _liveTimer.Stop();
            var doc = _liveDoc;
            if (doc == null) return;
            Live ready;
            bool counts = true;
            // Undo from CorelDRAW's Edit menu (bugs batch 2026-12-07): no keys are down then, so it looked like any edit and
            // the link made an undo step that lost Redo. Redo can only be clicked right after an Undo (any new edit clears
            // it), so while it can be clicked nothing is linked now, as for Undo by key (the next page switch links)
            bool byMenu = false;
            // only on a drawing with linked faces (fix 2026-12-07): the menu walk and the log line are not for other drawings
            bool linkedDoc = false;
            if (!_liveUndo) { try { linkedDoc = ToolKit.GetDocTag(doc, DocTag) == "1"; } catch { } }
            if (!_liveUndo && linkedDoc && RedoWaiting()) { _liveUndo = true; byMenu = true; }
            try { ready = Ready(doc, _liveUndo, true, out counts); }
            catch (Exception ex) { Log.Write("shape builder: face links not checked after an edit: " + ex.Message); ready = Live.Skip; }
            if (ready == Live.Wait && (!counts || ++_liveWaits < MaxWaits)) { _liveTimer.Start(); return; }
            bool undo = _liveUndo;
            _liveDoc = null; _liveUndo = false; _liveWaits = 0;
            if (ready == Live.Skip)
            {
                if (undo) Log.Write("shape builder: Undo / Redo " + (byMenu ? "(Redo can be clicked)" : "by key") + " on a drawing with linked faces: nothing linked now (the next page switch links)");
                return;
            }
            if (ready == Live.Wait) { Log.Write("shape builder: face designs not linked after an edit: waited too long (mouse down, another tool at work, another drawing in front)"); return; }
            Page active = null;
            try { active = doc.ActivePage; } catch { }
            // the page the edit was made on (the one in front) wins when both sides changed
            Auto(doc, active, "after an edit");
        }

        private static void OnPage(Document d, Page now)
        {
            // crash review 2026-12-09 (0.1.5): the 3D face pictures switch documents and pages while they are made; those
            // switches are not the owner's (and the page left is still the one the owner was on)
            if (Proof3D.Proof3DArt.Exporting) return;
            try
            {
                var left = _lastDoc != null && DocumentEvents.Same(_lastDoc, d) ? _lastPage : null;
                _lastDoc = d; _lastPage = now;
                if (Busy || d == null || ToolKit.GetDocTag(d, DocTag) != "1") return;
                PollHeard();
                // the page switch links what was edited before it, with the page left as the winner: an edit link waiting
                // for its timer is not needed any more
                if (_liveDoc != null && DocumentEvents.Same(_liveDoc, d) && !_liveUndo) { _liveDoc = null; _liveWaits = 0; try { _liveTimer?.Stop(); } catch { } }
                // the page in front "activated" again with no switch: CorelDRAW does that on Undo / Redo (seen after Undo of
                // a stone update, 2026-12-05). Only Undo / Redo of a link is followed then; nothing is linked, as linking
                // would make an undo step and lose Redo
                bool moved = !(left != null && now != null && SamePage(left, now));
                if (_pendingDoc != null && !DocumentEvents.Same(_pendingDoc, d)) _pendingSwitch = false;
                if (moved || !_pendingSwitch) _left = left;
                // a new switch: what was edited before it was on the page left (that page wins, until an edit on this one)
                if (moved || !_pendingSwitch) { _editedSinceSwitch = false; _switchAt = Environment.TickCount; }
                _pendingSwitch = _pendingSwitch || moved;
                _pendingDoc = d;
                _pageWaits = 0;
                if (_timer == null)
                {
                    _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(PageMs) };
                    _timer.Tick += (o, e) => PageTick();
                }
                _timer.Stop();
                _timer.Start();
            }
            catch (Exception ex) { Log.Write("shape builder: page switch not followed: " + ex.Message); }
        }

        private static void PageTick()
        {
            _timer.Stop();
            var doc = _pendingDoc;
            if (doc == null) return;
            Live ready;
            bool counts = true;
            try { ready = Ready(doc, false, true, out counts); }
            catch (Exception ex) { Log.Write("shape builder: face links not checked after a page switch: " + ex.Message); ready = Live.Skip; }
            if (ready == Live.Wait && (!counts || ++_pageWaits < MaxWaits)) { _timer.Start(); return; }
            var lp = _left; bool sw = _pendingSwitch, editedHere = _editedSinceSwitch;
            _pendingDoc = null; _left = null; _pendingSwitch = false; _editedSinceSwitch = false; _pageWaits = 0;
            if (ready != Live.Go) return;
            if (!sw) { FollowOnly(doc); return; }
            // when both sides of a face changed, the page edited last wins: the page left, unless the user edited the page in
            // front after the switch (a name typed there while the link waited); then that page, as after an edit (LiveTick)
            if (editedHere) { try { lp = doc.ActivePage; } catch { } }
            Auto(doc, lp, "after a page switch");
        }

        // no page switch: only an Undo / Redo of the last link is followed (marks and tags), nothing is copied
        private static void FollowOnly(Document d)
        {
            if (Busy) return;
            try
            {
                var app = ToolKit.App;
                if (app == null || !DocumentEvents.Same(app.ActiveDocument, d)) return;
                try { if (!app.EventsEnabled || app.Optimization) return; } catch { return; }
                Log.Write("shape builder: page brought to the front again without a switch (Undo / Redo?): nothing linked");
                ToolKit.Look(x => FollowUndo(x));
            }
            catch (Exception ex) { Log.Write("shape builder: Undo / Redo of a face link not followed: " + ex.Message); }
        }

        // links now when something changed (one undo step "Link face designs"). prefer: the page whose side wins when both
        // sides of a face changed. When it cannot run now (another tool at work, another drawing in front) or fails, it is
        // tried again a second later (a failure up to 3 times in a row); what it could not copy is logged
        private const int SlowMs = 250;

        // known: the caller has just looked (Needed) and something is to be linked (the check, SbLinks.Poll.cs)
        private static void Auto(Document d, Page prefer, string when, bool known = false)
        {
            if (Busy) { Again(d, false); return; }
            try
            {
                var app = ToolKit.App;
                if (app == null) return;
                // another drawing in front, or another DeepCarve tool at work (its events are off: the timer can tick inside
                // its dialog's message loop): never start an undo step inside its one; tried again later
                bool ok;
                try { ok = DocumentEvents.Same(app.ActiveDocument, d) && app.EventsEnabled && !app.Optimization && !ToolAtWork(); } catch { ok = false; }
                if (!ok) { Again(d, false); return; }
                // how long the look and the link take is logged (2026-12-07): the look only when slow, the link always
                var watch = Stopwatch.StartNew();
                if (!known && !ToolKit.Look(x => Needed(x, null, prefer)))
                {
                    _retries = 0;
                    if (watch.ElapsedMilliseconds >= SlowMs) Log.Write("shape builder: face links looked at " + when + " (nothing to link) in " + watch.ElapsedMilliseconds + " ms");
                    return;
                }
                long looked = watch.ElapsedMilliseconds;
                var notes = new List<string>();
                Busy = true;
                try { ToolKit.Run("Link face designs", x => Sync(x, null, prefer, null, notes)); }
                finally { Busy = false; StampCopy(); }
                _retries = 0;
                // the link's own new step has just cleared Redo. Looked at once CorelDRAW is idle (it may only update its
                // menu states then), and only two wrong readings in a row turn the Edit menu check off (links after an edit
                // then work as before); a right reading starts the count again
                if (_redoGuid != null && !_redoUntrusted) CheckRedoLater();
                Log.Write("shape builder: face links " + when + ": looked in " + looked + " ms, linked in " + (watch.ElapsedMilliseconds - looked) + " ms");
                foreach (var s in notes.Distinct()) Log.Write("shape builder: face link " + when + ": " + s);
            }
            catch (Exception ex)
            {
                Log.Write("shape builder: face designs not linked " + when + ": " + ex.Message);
                Again(d, true);
            }
        }

        // the automatic link tried again a second later (as after an edit)
        private static void Again(Document d, bool failed)
        {
            if (failed && ++_retries > 3) { Log.Write("shape builder: face links failed 3 times in a row; the next edit or page switch tries again"); _retries = 0; return; }
            bool was = Busy;
            Busy = false;
            try { OnEdit(d, false, true); } finally { Busy = was; }
        }
    }
}
