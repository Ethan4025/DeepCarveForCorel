using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Proof3D;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.ShapeBuilder
{
    // The check for changes CorelDRAW raises no event for. Part of SbLinks (SbLinks.Auto.cs holds the link after an event).
    internal static partial class SbLinks
    {
        // ------------------------------------------------------------------ the check (owner, 2026-12-10)
        // "It is taking about 6 seconds right now to update the 3D design." The log showed why: a text's font (and some fill
        // and size changes made from the Property Bar or a docker) raised no ShapeChange event in CorelDRAW, so neither the
        // face links nor the 3D view heard of it; the change only showed after "Link Drawing Now" or a page switch, and the
        // "ms after the last edit" line counted from an edit minutes old. Now, only while the Shape Builder's 3D view shows
        // a stone, the same cheap look the link makes after every edit (Needed: the fingerprints of the linked designs,
        // tens of ms, nothing copied, no temporary document) runs about every 0.7 s while CorelDRAW is idle. When it finds a
        // change it links at once (Auto) and tells the 3D views (DrawingWatch.Poke), and the time is counted from there.
        // It never looks while a mouse button is down, text is being typed, any tool but Pick, Zoom or Pan is in hand,
        // another DeepCarve tool or a Shape Builder action is at work, CorelDRAW is not the program in front, an edit or a
        // link copy was just made (the events' own path is at work then, and the 1 s wait after a copy is kept), or for a
        // few seconds after Ctrl+Z / Ctrl+Y (a link then would make an undo step and lose Redo).
        // Review 2026-12-10: nor while a CorelDRAW dialog, menu or drop-down list is open (PollHostIdle), while Redo can be
        // clicked (the last thing done was an Undo, also from the Edit menu: the link would lose Redo), or in a drawing
        // whose unit is not inches (the look would set the unit and put it back each time; such a drawing links after an
        // edit or a page switch as before). And trying fonts one after another does not stop it: a link counts as "left
        // something to link" only when a second look right after it still finds something.

        /// <summary>How often the check looks, at most (ms).</summary>
        internal const int PollMs = 700;
        /// <summary>How long after Undo / Redo by key the check holds off (the link's own undo step would lose Redo).</summary>
        internal const int PollUndoHoldMs = 8000;
        /// <summary>After this many links in a row that left something to link, the check stops until the next edit.</summary>
        internal const int PollMaxStreak = 2;

        private static DispatcherTimer _pollTimer;
        private static bool _pollView;
        private static int _pollLookMs, _pollLookTick, _pollUndoTick, _pollStreak, _pollFails;
        private static bool _pollStuck, _pollUnitSaid;
        private static uint _pollPid;

        /// <summary>
        /// Why the check does not look right now, or null to look (pure; FaceLinksSelfTest). "view": the 3D view does not
        /// show; "busy": a Shape Builder action, a face link, a 3D export or another DeepCarve tool is at work, CorelDRAW's
        /// events are off, or a link after an event is already waiting; "away": CorelDRAW is not the program in front;
        /// "unlinked": the drawing has no linked faces; "typing", "mouse", "tool": the owner is at work (any tool but Pick,
        /// Zoom or Pan counts); "edit", "link": an edit or a link copy was just made (Proof3DSteps.QuietMs, LinkQuietMs);
        /// "undo": Undo / Redo keys were just pressed; "stuck": the last links left something to link; "pace": the last look
        /// was too short a time ago (<see cref="PollSpacing"/>).
        /// </summary>
        internal static string PollGate(bool viewOn, bool busy, bool eventsOn, bool appInFront, bool linked, bool editingText, bool mouseDown,
            bool looksOnlyTool, int msSinceEdit, int msSinceCopy, int msSinceUndoKeys, bool stuck, int msSinceLook, int lastLookMs)
        {
            if (!viewOn) return "view";
            if (busy || !eventsOn) return "busy";
            if (!appInFront) return "away";
            if (!linked) return "unlinked";
            if (editingText) return "typing";
            if (mouseDown) return "mouse";
            if (!looksOnlyTool) return "tool";
            if (msSinceEdit >= 0 && msSinceEdit < Proof3DSteps.QuietMs) return "edit";
            if (msSinceCopy >= 0 && msSinceCopy < Proof3DSteps.LinkQuietMs) return "link";
            if (msSinceUndoKeys >= 0 && msSinceUndoKeys < PollUndoHoldMs) return "undo";
            if (stuck) return "stuck";
            if (msSinceLook >= 0 && msSinceLook < PollSpacing(lastLookMs)) return "pace";
            return null;
        }

        /// <summary>The least time between two looks (pure): <see cref="PollMs"/>, and never more than about an eighth of
        /// CorelDRAW's time for a slow look (a big drawing: a look of 200 ms comes every 1.6 s), at most every 10 s.</summary>
        internal static int PollSpacing(int lastLookMs) => Math.Max(PollMs, Math.Min(10000, Math.Max(0, lastLookMs) * 8));

        /// <summary>
        /// Whether CorelDRAW's own window is free for a look and a link (pure): its main window takes input (no dialog is
        /// open over it), no window holds the mouse (a drag, an open drop-down list), and no menu, pop-up menu or window
        /// move / size is under way (guiFlags: GetGUIThreadInfo's GUI_INMOVESIZE 2, GUI_INMENUMODE 4, GUI_SYSTEMMENUMODE 8,
        /// GUI_POPUPMENUMODE 16).
        /// </summary>
        internal static bool PollHostIdle(bool mainEnabled, bool captured, uint guiFlags)
            => mainEnabled && !captured && (guiFlags & (0x2u | 0x4u | 0x8u | 0x10u)) == 0;

        /// <summary>The count of links in a row that left something to link, after one more link (pure): one more when a
        /// look right after the link still finds something, else none (trying fonts one after another never counts).</summary>
        internal static int PollStreakAfter(int streak, bool stillNeeded) => stillNeeded ? Math.Max(0, streak) + 1 : 0;

        /// <summary>Whether the check stops after this many links in a row that each left something to link (pure).</summary>
        internal static bool PollGivesUp(int streak) => streak >= PollMaxStreak;

        /// <summary>
        /// The Shape Builder's page says whether its 3D view shows a stone ("view3d" { on }). The check runs only then (and
        /// only while the docker is shown). Called on CorelDRAW's thread.
        /// </summary>
        internal static void PollView(bool on)
        {
            _pollView = on;
            _pollStuck = false; _pollStreak = 0; _pollFails = 0;
            try
            {
                if (on)
                {
                    if (_pollTimer == null)
                    {
                        // ApplicationIdle: it ticks only once CorelDRAW has nothing else to do
                        _pollTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(PollMs) };
                        _pollTimer.Tick += (o, e) => CrashGuard.Safe("shape builder: check for changes", PollTick);
                    }
                    _pollTimer.Start();
                }
                else _pollTimer?.Stop();
            }
            catch (Exception ex) { Log.Write("shape builder: the check for changes was not " + (on ? "started" : "stopped") + ": " + ex.Message); }
        }

        // an edit CorelDRAW did raise an event for: the check may look again (SbLinks.OnEdit, OnPage)
        private static void PollHeard() { _pollStuck = false; _pollStreak = 0; }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        private static bool AppInFront()
        {
            try
            {
                var h = GetForegroundWindow();
                if (h == IntPtr.Zero) return false;
                GetWindowThreadProcessId(h, out uint pid);
                if (_pollPid == 0) { using (var me = Process.GetCurrentProcess()) _pollPid = (uint)me.Id; }
                return pid == _pollPid;
            }
            catch { return true; }
        }

        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetCapture();
        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public int cbSize; public uint flags;
            public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
            public int left, top, right, bottom;
        }
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint idThread, ref GuiThreadInfo info);
        // no dialog over CorelDRAW's main window, no window holding the mouse, no menu open (what cannot be read counts as
        // not idle; as ArtboardService.HostIdle for the autosave)
        private static bool HostIdle()
        {
            try
            {
                var main = ToolKit.MainWindow;
                if (main == IntPtr.Zero) return false;
                bool captured = GetCapture() != IntPtr.Zero;
                var g = new GuiThreadInfo { cbSize = Marshal.SizeOf(typeof(GuiThreadInfo)) };
                // thread 0: the thread of the window in front (ours: AppInFront was checked first)
                if (!GetGUIThreadInfo(0, ref g)) return false;
                captured = captured || g.hwndCapture != IntPtr.Zero || g.hwndMenuOwner != IntPtr.Zero || g.hwndMoveSize != IntPtr.Zero;
                return PollHostIdle(IsWindowEnabled(main), captured, g.flags);
            }
            catch { return false; }
        }
        // down now, or pressed since the last look at it (GetAsyncKeyState's low bit; best effort)
        private static bool Pressed(int vk) { try { return (GetAsyncKeyState(vk) & 0x8001) != 0; } catch { return false; } }

        private static void PollTick()
        {
            if (!_pollView) { try { _pollTimer?.Stop(); } catch { } return; }
            int now = Environment.TickCount;
            // Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z since the last tick: read on every tick, whatever else waits
            bool ctrl = Pressed(0x11), z = Pressed(0x5A), y = Pressed(0x59);
            if (ctrl && (z || y)) _pollUndoTick = now == 0 ? 1 : now;
            try
            {
                var app = ToolKit.App;
                if (app == null) return;
                // the cheap reasons first: nothing of CorelDRAW is read while one of them holds
                bool busy = Busy || Proof3DArt.Exporting || ToolAtWork() || _liveDoc != null || _pendingDoc != null;
                int sinceEdit = Proof3DSteps.Since(DrawingWatch.LastEditTick), sinceCopy = Proof3DSteps.Since(LastCopyTick),
                    sinceUndo = Proof3DSteps.Since(_pollUndoTick), sinceLook = Proof3DSteps.Since(_pollLookTick);
                bool mouse = MouseDown();
                if (PollGate(true, busy, true, true, true, false, mouse, true, sinceEdit, sinceCopy, sinceUndo, _pollStuck, sinceLook, _pollLookMs) != null) return;
                if (!AppInFront() || !ShapeBuilderDocker.Visible) return;
                // review 2026-12-10: never inside a CorelDRAW dialog, an open menu or a drop-down list
                if (!HostIdle()) return;
                Document d = null;
                bool eventsOn = false, editing = false, looksOnly = false, linked = false;
                try { eventsOn = app.EventsEnabled && !app.Optimization; } catch { }
                try { d = app.ActiveDocument; } catch { }
                if (d == null || !eventsOn) return;
                try { linked = ToolKit.GetDocTag(d, DocTag) == "1"; } catch { }
                if (!linked) return;
                // a tool or text editing that cannot be read counts as the owner at work
                try { looksOnly = Proof3DSteps.LooksOnly(app.ActiveTool); } catch { looksOnly = false; }
                try { editing = d.SelectionInfo.IsEditingText; } catch { editing = true; }
                if (PollGate(true, busy, eventsOn, true, linked, editing, mouse, looksOnly, sinceEdit, sinceCopy, sinceUndo, _pollStuck, sinceLook, _pollLookMs) != null) return;

                // review 2026-12-10: a drawing not in inches would have its unit set and put back by every look; it is not
                // checked (it links after an edit or a page switch as before)
                bool inches = false;
                try { inches = d.Unit == cdrUnit.cdrInch; } catch { }
                if (!inches)
                {
                    if (!_pollUnitSaid) { _pollUnitSaid = true; Log.Write("shape builder: the check for changes rests in a drawing whose unit is not inches (it links after an edit or a page switch)"); }
                    return;
                }
                // review 2026-12-10: the last thing done was an Undo (Redo can be clicked, also after Undo from the Edit
                // menu): a link would make an undo step and lose Redo, as after an edit (LiveTick)
                if (RedoWaiting()) return;

                Page active = null;
                try { active = d.ActivePage; } catch { }
                var watch = Stopwatch.StartNew();
                bool need = ToolKit.Look(x => Needed(x, null, active));
                _pollLookMs = (int)watch.ElapsedMilliseconds;
                _pollLookTick = Environment.TickCount == 0 ? 1 : Environment.TickCount;
                _pollFails = 0;
                if (!need) { _pollStreak = 0; return; }
                // found: the time to the 3D view is counted from here, the link runs now, and the 3D views are told
                DrawingWatch.ChangeSeen();
                Log.Write("shape builder: a change CorelDRAW gave no event for was found by the check (looked in " + _pollLookMs + " ms)");
                Auto(d, active, "after a check", true);
                DrawingWatch.Poke(d);
                // review 2026-12-10: only a link that left something to link counts (looked at again right here); a new
                // change made after it (the next font tried) is not one. What cannot be looked at counts as left
                bool left = true;
                try { left = ToolKit.Look(x => Needed(x, null, active)); } catch { }
                _pollLookTick = Environment.TickCount == 0 ? 1 : Environment.TickCount;
                _pollStreak = PollStreakAfter(_pollStreak, left);
                if (PollGivesUp(_pollStreak))
                {
                    _pollStuck = true;
                    Log.Write("shape builder: the check for changes linked " + PollMaxStreak + " times in a row and something is still left to link; it waits for the next edit or page switch");
                }
            }
            catch (Exception ex)
            {
                // three failures in a row: the check stops until the 3D view is shown again (never a loop of errors)
                if (++_pollFails >= 3)
                {
                    _pollView = false;
                    try { _pollTimer?.Stop(); } catch { }
                    Log.Write("shape builder: the check for changes failed 3 times in a row and is off until the 3D view is shown again: " + ex.Message);
                }
            }
        }
    }
}
