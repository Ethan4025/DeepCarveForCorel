using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    // Pieces, part: watching moves (noting the selection, telling a move from Undo, and the follow-up:
    // riders, snapping and joint lines), and tidying joint lines when shapes are made or deleted.
    public static partial class Pieces
    {
        // ------------------------------------------------------------------ watching moves

        private sealed class Sel
        {
            public Shape S;
            public int Id;
            public PieceBox Box;
            public double Rot;
        }

        private sealed class Snapshot
        {
            public Document Doc;
            public Page Page;
            public readonly List<Sel> Selected = new List<Sel>();
            public Scan Scan;     // null when no piece is selected
        }

        private static Snapshot _snap;
        private static bool _busy, _started;
        private static DispatcherTimer _timer;
        private static Document _pending;
        // shapes made or deleted (paste, duplicate, delete, cut): their joint lines are tidied a moment later
        private static DispatcherTimer _tidyTimer;
        private static Document _tidyDoc;
        private static bool _tidyAdd;

        /// <summary>The last real move of pieces in a drawing and what our follow-up left behind (to tell Undo from a new move).</summary>
        private sealed class LastMove
        {
            public Document Doc;
            public Dictionary<int, PieceBox> Before = new Dictionary<int, PieceBox>();    // the moved pieces before the user's move
            public Dictionary<int, PieceBox> Dropped = new Dictionary<int, PieceBox>();   // where the user's move left them (before snapping)
            public double DX, DY, SDX, SDY;                                               // the user's move, then our snap
            public bool Step;                                                             // our follow-up made an undo step
            public List<(Shape S, PieceBox Box)> Riders = new List<(Shape, PieceBox)>();  // riders where the follow-up left them
            public List<PieceJoint> Joints;                                               // joint lines after the follow-up (null: not touched)
        }
        private static readonly List<LastMove> _last = new List<LastMove>();

        /// <summary>Starts watching moves (once). Called when CorelDRAW's document events start, and when the tool list loads.</summary>
        internal static void Start()
        {
            if (_started) return;
            _started = true;
            DocumentEvents.SelectionChanged += OnSelection;
            DocumentEvents.Activated += d => NoteSoon();
            DocumentEvents.ShapeMoved += OnShape;
            DocumentEvents.ShapeTransformed += OnShape;
            DocumentEvents.ShapeCreated += OnCreated;
            DocumentEvents.ShapesDeleted += (d, n) => Safe("delete", () => Tidy(d, false));
            // a DeepCarve tool may have moved, resized or replaced the selected piece: note it again once the tool is done
            DocumentEvents.ToolFinished += d =>
            {
                if (_busy) return;
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (!_busy && (_timer == null || !_timer.IsEnabled)) Safe("tool finished", () => Note(Active));
                }));
            };
            DocumentEvents.Closing += d =>
            {
                _closingAt = Environment.TickCount;
                lock (_last) _last.RemoveAll(h => DocumentEvents.Same(h.Doc, d));
                if (_snap != null && DocumentEvents.Same(_snap.Doc, d)) _snap = null;
                if (_pending != null && DocumentEvents.Same(_pending, d)) _pending = null;
                if (_tidyDoc != null && DocumentEvents.Same(_tidyDoc, d)) _tidyDoc = null;
            };
        }

        private static LastMove Last(Document d)
        {
            lock (_last) { foreach (var m in _last) if (DocumentEvents.Same(m.Doc, d)) return m; }
            return null;
        }

        private static void SetLast(LastMove m)
        {
            lock (_last)
            {
                _last.RemoveAll(h => DocumentEvents.Same(h.Doc, m.Doc));
                _last.Add(m);
                if (_last.Count > 20) _last.RemoveAt(0);
            }
        }

        // ------------------------------------------------------------------ shapes made or deleted

        private static void OnCreated(Document d, Shape s)
        {
            if (_busy || d == null || !On(JointsKey)) return;
            Safe("create", () =>
            {
                if (IsJoint(s)) return;     // a joint line put back by Undo: never answered (that would undo the Undo)
                var k = KindOf(s);
                if (k == PieceKind.Builder || k == PieceKind.Granite || k == PieceKind.Marked) Tidy(d, true);
            });
        }

        /// <summary>
        /// Soon (once the mouse is up): removes joint lines whose pieces are gone, and, when <paramref name="add"/>,
        /// draws the missing ones (a pasted or duplicated piece touching another). Deletes only remove and creates only
        /// add, so Undo / Redo of our own joint lines never sets off another change.
        /// </summary>
        private static void Tidy(Document d, bool add)
        {
            if (_busy || d == null) return;
            if (_tidyDoc != null && !DocumentEvents.Same(_tidyDoc, d)) _tidyAdd = false;
            _tidyDoc = d;
            _tidyAdd |= add;
            if (_tidyTimer == null)
            {
                _tidyTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
                _tidyTimer.Tick += (o, e) =>
                {
                    if (MouseDown() || (_timer != null && _timer.IsEnabled)) return;   // a move first
                    _tidyTimer.Stop();
                    var doc = _tidyDoc; var a = _tidyAdd;
                    _tidyDoc = null; _tidyAdd = false;
                    if (doc != null) Safe("joint lines", () => TidyNow(doc, a));
                };
            }
            _tidyTimer.Stop();
            _tidyTimer.Start();
        }

        private static void TidyNow(Document d, bool add)
        {
            if (_busy || !DocumentEvents.Same(d, Active)) return;
            Page page;
            try { page = d.ActivePage; } catch { return; }
            var work = InInches(d, () =>
            {
                var scan = Read(d, page);
                var gone = scan.Joints.Where(j => Orphan(j.S, scan, page)).ToList();
                var missing = new List<PieceJoint>();
                if (add && On(JointsKey))
                {
                    var have = scan.Joints.Where(j => !gone.Contains(j)).Select(j => j.J).ToList();
                    foreach (var w in PiecesGeometry.Joints(scan.PieceItems))
                    {
                        var back = new PieceJoint { X1 = w.X2, Y1 = w.Y2, X2 = w.X1, Y2 = w.Y1 };
                        if (!have.Any(h => h.SameAs(w) || h.SameAs(back))) missing.Add(w);
                    }
                }
                return (Gone: gone.Select(j => j.S).ToList(), Missing: missing);
            });
            if (work.Gone.Count == 0 && work.Missing.Count == 0) return;
            _busy = true;
            try { ToolKit.Run("Joint lines", doc => EditJoints(page, work.Gone, work.Missing)); }
            finally { _busy = false; }
            Log.Write("pieces: joint lines tidied (" + work.Gone.Count + " removed, " + work.Missing.Count + " drawn)");
            Note(d);
        }

        private static void Safe(string what, Action a)
        {
            try { a(); }
            catch (Exception ex) { Log.Write("pieces: " + what + " failed: " + ex.Message); }
        }

        private static Document Active
        {
            get { try { return ToolKit.App?.ActiveDocument; } catch { return null; } }
        }

        private static void OnSelection()
        {
            if (_busy) return;
            Safe("selection", () =>
            {
                // a move still waiting keeps the selection it was made with: the timer deals with it once
                // CorelDRAW has finished this notification and the mouse is up, then notes the new selection
                if (_timer != null && _timer.IsEnabled && _pending != null) return;
                // the usual case (same drawing as the last note, no drawing closed just now) is noted at once, as
                // before, so a piece clicked and dragged in one motion still snaps; only a new or just-switched
                // drawing, or one right after a close (the crash case), waits until CorelDRAW is done
                var d = Active;
                if (d != null && _snap != null && DocumentEvents.Same(_snap.Doc, d) &&
                    unchecked(Environment.TickCount - _closingAt) >= 1000) Note(d);
                else NoteSoon();
            });
        }

        private static bool _noteQueued;
        private static int _closingAt = int.MinValue;
        private static DispatcherTimer _noteLater;

        /// <summary>
        /// Notes the selection once CorelDRAW's own notification has finished, never inside it: reading the drawing
        /// (and switching its units) from the selection/activate callback crashed CorelDRAW when a drawing was closed
        /// and a new one made right after (found 2026-12-04, see PanelsLineWidth.Start). The old note is dropped at
        /// once. Normal priority runs ahead of waiting input, so the note is normally taken before a drag is let go;
        /// a move already waiting when it runs gets no follow-up (nothing is changed) and the note is taken after it.
        /// </summary>
        private static void NoteSoon()
        {
            _snap = null;
            QueueNote();
        }

        private static void QueueNote()
        {
            if (_noteQueued || !AnyOn) return;
            _noteQueued = true;
            try
            {
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                {
                    _noteQueued = false;
                    if (_busy || (_timer != null && _timer.IsEnabled && _pending != null)) return;
                    // a drawing closed a moment ago: CorelDRAW may still be tearing it down (or making the next one)
                    if (unchecked(Environment.TickCount - _closingAt) < 1000) { NoteLater(); return; }
                    Safe("selection", () => Note(Active));
                }));
            }
            catch { _noteQueued = false; }
        }

        private static void NoteLater()
        {
            try
            {
                if (_noteLater == null)
                {
                    _noteLater = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(1100) };
                    _noteLater.Tick += (o, e) => { _noteLater.Stop(); QueueNote(); };
                }
                _noteLater.Stop(); _noteLater.Start();
            }
            catch { }
        }

        private static void OnShape(Document d, Shape s)
        {
            if (_busy || d == null || !AnyOn) return;
            _pending = d;
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
                _timer.Tick += (o, e) =>
                {
                    if (MouseDown()) return;   // still dragging: try again on the next tick
                    _timer.Stop();
                    var p = _pending; _pending = null;
                    if (p != null) Safe("move", () => Process(p));
                };
            }
            _timer.Stop();
            _timer.Start();
        }

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        private static bool MouseDown()
        {
            try { return (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0; } catch { return false; }
        }

        /// <summary>Notes the selection of this drawing (when it is the active one), and what rides on what.</summary>
        private static void Note(Document d)
        {
            _snap = null;
            if (d == null || !AnyOn || !DocumentEvents.Same(d, Active)) return;
            _snap = InInches(d, () =>
            {
                var snap = new Snapshot { Doc = d };
                try { snap.Page = d.ActivePage; } catch { return null; }
                ShapeRange range = null;
                try { range = d.SelectionRange; } catch { }
                if (range == null || range.Count == 0) return snap;
                bool maybePiece = false;
                foreach (Shape s in range)
                {
                    try
                    {
                        if (IsJoint(s)) continue;
                        double rot = 0; try { rot = s.RotationAngle; } catch { }
                        snap.Selected.Add(new Sel { S = s, Id = s.StaticID, Box = BoxOf(s), Rot = rot });
                        var k = KindOf(s);
                        if (k == PieceKind.Builder || k == PieceKind.Granite || k == PieceKind.Marked) maybePiece = true;
                    }
                    catch { }
                }
                if (maybePiece) snap.Scan = Read(d, snap.Page);
                return snap;
            });
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-4;

        /// <summary>
        /// True when this move is CorelDRAW undoing the last move (or our follow-up of it), so it must be left alone.
        /// A move counts only when it exactly reverses that move AND our follow-up is no longer as we left it
        /// (Ctrl+Z puts riders, joint lines and the snap back first). A nudge back by hand leaves our follow-up
        /// in place, so it is a real move and its riders follow.
        /// </summary>
        private static bool LooksLikeUndo(Document d, Page page, LastMove last, List<(Sel Was, PieceBox Box, double Rot)> now,
                                          HashSet<int> pieces, double dx, double dy)
        {
            if (last == null) return false;
            var moved = now.Where(n => pieces.Contains(n.Was.Id)).ToList();
            if (moved.Count == 0 || moved.Any(n => !last.Before.ContainsKey(n.Was.Id))) return false;
            bool snapped = Math.Abs(last.SDX) > 1e-6 || Math.Abs(last.SDY) > 1e-6;

            // 0) Redo of our follow-up: everything is back exactly where the follow-up left it
            if (last.Step && moved.All(n => n.Box.SameAs(last.Dropped[n.Was.Id].Moved(last.SDX, last.SDY), 1e-4)))
            {
                bool ridersThere = InInches(d, () =>
                {
                    foreach (var (s, box) in last.Riders)
                    {
                        try { if (!BoxOf(s).SameAs(box, 1e-4)) return false; } catch { return false; }
                    }
                    return true;
                });
                if (ridersThere) return true;
            }

            // 1) our snap undone (Ctrl+Z once after a snap): back by the snap, onto where the user had let go
            if (last.Step && snapped && Near(dx, -last.SDX) && Near(dy, -last.SDY)
                && moved.All(n => n.Box.SameAs(last.Dropped[n.Was.Id], 1e-4)))
                return true;

            // 2) the user's own move undone: back by that move, onto where the pieces were before it
            if (!(Near(dx, -last.DX) && Near(dy, -last.DY) && moved.All(n => n.Box.SameAs(last.Before[n.Was.Id], 1e-4))))
                return false;
            if (!last.Step) return true;          // nothing of ours to tell by; leaving it alone does no harm
            // ...only once our follow-up has itself been undone
            if (snapped && moved.All(n => n.Was.Box.SameAs(last.Dropped[n.Was.Id], 1e-4))) return true;
            return InInches(d, () =>
            {
                foreach (var (s, box) in last.Riders)
                {
                    try { if (!BoxOf(s).SameAs(box, 1e-4)) return true; }
                    catch { return true; }        // gone
                }
                if (last.Joints != null)
                {
                    var have = Read(d, page).Joints.Select(j => j.J).ToList();
                    if (!PiecesGeometry.SameJoints(last.Joints, have)) return true;
                }
                return false;
            });
        }

        /// <summary>After a move or transform of shapes in <paramref name="d"/>: riders, snapping and joint lines.</summary>
        private static void Process(Document d)
        {
            if (_busy) return;
            if (d == null || !DocumentEvents.Same(d, Active)) { Note(Active); return; }
            var snap = _snap;
            if (snap == null || !DocumentEvents.Same(snap.Doc, d) || snap.Selected.Count == 0 || snap.Scan == null) { Note(d); return; }
            _busy = true;
            try { Follow(d, snap); }
            finally { _busy = false; Note(d); }
        }

        private static void Follow(Document d, Snapshot snap)
        {
            // what happened to the selection
            var now = InInches(d, () =>
            {
                var list = new List<(Sel Was, PieceBox Box, double Rot)>();
                foreach (var s in snap.Selected)
                {
                    try
                    {
                        double rot = 0; try { rot = s.S.RotationAngle; } catch { }
                        list.Add((s, BoxOf(s.S), rot));
                    }
                    catch { return null; }    // deleted meanwhile
                }
                return list;
            });
            if (now == null || now.Count == 0) return;

            bool transformed = now.Any(n => !n.Box.SameSize(n.Was.Box) || Math.Abs(n.Rot - n.Was.Rot) > 1e-4);
            var scan = snap.Scan;
            var selIds = new HashSet<int>(now.Select(n => n.Was.Id));
            bool piecesSelected = selIds.Any(id => scan.Pieces.Contains(id));
            if (!piecesSelected) return;

            if (transformed)
            {
                // resized or turned: nothing rides or snaps; joint lines follow the new shape
                if (On(JointsKey) || scan.Joints.Count > 0) JointsOnly(d, snap.Page);
                return;
            }

            double dx = now[0].Box.L - now[0].Was.Box.L, dy = now[0].Box.B - now[0].Was.Box.B;
            if (Math.Abs(dx) < 1e-6 && Math.Abs(dy) < 1e-6) return;
            if (now.Any(n => Math.Abs(n.Box.L - n.Was.Box.L - dx) > 1e-4 || Math.Abs(n.Box.B - n.Was.Box.B - dy) > 1e-4)) return;   // not one move

            var riders = On(RideKey) ? PiecesGeometry.Riders(selIds, scan.Owner) : new HashSet<int>();
            riders.RemoveWhere(id => !scan.ById.TryGetValue(id, out var e) || e.Locked);

            // Undo: the last move reversed after our follow-up was undone; Redo of our follow-up: riders already moved along
            bool undo = LooksLikeUndo(d, snap.Page, Last(d), now, scan.Pieces, dx, dy);
            if (!undo && riders.Count > 0)
            {
                undo = InInches(d, () =>
                {
                    foreach (var id in riders)
                    {
                        try { if (BoxOf(scan.ById[id].S).SameAs(scan.ById[id].Item.Box.Moved(dx, dy), 1e-4)) return true; }
                        catch { }
                    }
                    return false;
                });
            }
            if (undo) { Log.Write("pieces: move looks like Undo/Redo, left alone"); return; }
            // remembered even when nothing follows, so undoing this move is recognised later
            var last = new LastMove { Doc = d, DX = dx, DY = dy };
            foreach (var n in now)
                if (scan.Pieces.Contains(n.Was.Id)) { last.Before[n.Was.Id] = n.Was.Box; last.Dropped[n.Was.Id] = n.Box; }
            SetLast(last);

            // snapping: the lowest moved pieces onto a piece below that is not moving
            var moving = new HashSet<int>(selIds); moving.UnionWith(riders);
            PieceSnap? sn = null;
            if (SnapOn())
            {
                var bottoms = scan.Entries.Where(e => moving.Contains(e.Item.Id) && scan.Pieces.Contains(e.Item.Id)
                                                      && !(scan.Owner.TryGetValue(e.Item.Id, out var o) && moving.Contains(o)))
                                          .Select(e => new PieceItem(e.Item.Id, e.Item.Box.Moved(dx, dy), e.Item.Kind, e.Item.Z, e.Item.Level)).ToList();
                var targets = scan.Entries.Where(e => !moving.Contains(e.Item.Id) && scan.Pieces.Contains(e.Item.Id)).Select(e => e.Item).ToList();
                // a piece resting on a piece is kept off it only when deliberately lifted (a mostly up/down move);
                // sliding it along (a mouse drag drifts a little up or down) drops it back onto it
                bool lift = Math.Abs(dy) > Math.Abs(dx);
                sn = PiecesGeometry.Snap(bottoms, targets, Distance, On(CenterKey),
                    (m, t) => lift && PiecesGeometry.RestsOn(scan.ById[m].Item.Box, scan.ById[t].Item.Box));
            }

            double sdx = sn?.DX ?? 0, sdy = sn?.DY ?? 0;

            // joint lines: only when they will be different afterwards (no empty undo steps)
            bool joints = false;
            if (On(JointsKey) || scan.Joints.Count > 0)
            {
                var after = scan.PieceItems.Select(p => moving.Contains(p.Id) ? new PieceItem(p.Id, p.Box.Moved(dx + sdx, dy + sdy), p.Kind, p.Z, p.Level) : p).ToList();
                var want = On(JointsKey) ? PiecesGeometry.Joints(after) : new List<PieceJoint>();
                joints = !PiecesGeometry.SameJoints(want, scan.Joints.Select(j => j.J).ToList());
            }
            if (riders.Count == 0 && sn == null && !joints) return;

            var name = sn != null ? "Snap granite piece" : riders.Count > 0 ? "Move with granite piece" : "Joint lines";
            int moved = 0;
            last.Step = true;
            last.SDX = sdx; last.SDY = sdy;
            ToolKit.Run(name, doc =>
            {
                foreach (var id in riders)
                {
                    try { scan.ById[id].S.Move(dx + sdx, dy + sdy); moved++; }
                    catch (Exception ex) { Log.Write("pieces: rider not moved: " + ex.Message); }
                }
                if (sn != null) foreach (var n in now)
                {
                    try { n.Was.S.Move(sdx, sdy); }
                    catch (Exception ex) { Log.Write("pieces: piece not snapped: " + ex.Message); }
                }
                if (joints || sn != null || riders.Count > 0) RedrawJoints(doc, snap.Page);

                // what the follow-up left behind (inches here), to tell a later Ctrl+Z from a nudge back
                foreach (var id in riders)
                {
                    try { var s = scan.ById[id].S; last.Riders.Add((s, BoxOf(s))); } catch { }
                }
                if (joints || sn != null || riders.Count > 0)
                {
                    try { last.Joints = Read(doc, snap.Page).Joints.Select(j => j.J).ToList(); } catch { }
                }
            });

            Log.Write("pieces: " + moved + " riders moved" + (sn != null ? ", snapped onto a piece below" : ""));
        }

        /// <summary>Redraws the joint lines as their own undo step, only when they changed.</summary>
        private static void JointsOnly(Document d, Page page)
        {
            bool changed = InInches(d, () =>
            {
                var scan = Read(d, page);
                var want = On(JointsKey) ? PiecesGeometry.Joints(scan.PieceItems) : new List<PieceJoint>();
                return !PiecesGeometry.SameJoints(want, scan.Joints.Select(j => j.J).ToList());
            });
            if (changed) ToolKit.Run("Joint lines", doc => RedrawJoints(doc, page));
        }
    }
}
