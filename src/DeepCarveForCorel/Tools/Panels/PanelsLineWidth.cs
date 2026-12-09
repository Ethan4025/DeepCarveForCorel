using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Panels keep their line width: after the person stretches or resizes a panel (a panel the Panels group built,
    /// or a shape marked as a family-name, names-and-dates or epitaph panel), the lines around it are made again at their own
    /// width and the panel's outline gets its width back. One undo step ("Keep panel line width") after the resize.
    ///
    /// The width each piece keeps comes from its tag (DeepCarvePanelRing / DeepCarvePanelEdges / DeepCarvePanelLine),
    /// or, for older panels without tags, from a note taken when the piece was selected (before the resize).
    /// It only acts when a line is no longer its width, so Ctrl+Z of the resize (which puts the lines back as they
    /// were) sets off nothing. Our own tools turn CorelDRAW's events off while they work, so they are not seen.
    /// Lines inside a group are made again in the same group (PanelsModel.Place), so grouped panels keep their width too.
    /// </summary>
    internal static class PanelsLineWidth
    {
        public const string Key = "panels.keep-line-width";

        public static bool On => ToolSettings.Switch(Key, true);

        private sealed class Note
        {
            public double? Width;
            public PanelRingSpec Ring;
            public List<double> Edges;
        }

        private static bool _started, _busy;
        private static Document _noteDoc;
        private static readonly Dictionary<int, Note> _notes = new Dictionary<int, Note>();
        private static DispatcherTimer _timer;
        private static Document _pending;
        private static readonly List<Shape> _changed = new List<Shape>();

        /// <summary>Starts watching resizes (once).</summary>
        internal static void Start()
        {
            if (_started) return;
            _started = true;
            // Never inside CorelDRAW's own notification: reading the drawing (and switching its units) from the
            // selection/activate callback crashed CorelDRAW when a drawing was closed and a new one made right after
            // (found 2026-12-04). The note is taken once CorelDRAW is idle, one at a time.
            DocumentEvents.SelectionChanged += () => { if (!_busy && !(_timer?.IsEnabled ?? false)) RememberSoon(); };
            DocumentEvents.Activated += d => RememberSoon();
            DocumentEvents.ShapeTransformed += OnTransformed;
            DocumentEvents.Closing += d =>
            {
                _closingAt = Environment.TickCount;
                if (_noteDoc != null && DocumentEvents.Same(_noteDoc, d)) { _noteDoc = null; _notes.Clear(); }
                if (_pending != null && DocumentEvents.Same(_pending, d)) { _pending = null; _changed.Clear(); }
            };
            DocumentEvents.ToolFinished += d =>
            {
                if (_busy) return;
                RememberSoon();
            };
        }

        private static void Safe(string what, Action a)
        {
            try { a(); }
            catch (Exception ex) { Log.Write("panels: line width " + what + " failed: " + ex.Message); }
        }

        private static Document Active
        {
            get { try { return ToolKit.App?.ActiveDocument; } catch { return null; } }
        }

        private static T InInches<T>(Document d, Func<T> read)
        {
            var unit = d.Unit;
            try { d.Unit = cdrUnit.cdrInch; return read(); }
            finally { try { d.Unit = unit; } catch { } }
        }

        // the panel pieces in a shape (itself, or inside a group)
        private static void PiecesIn(Shape s, List<Shape> into, int depth = 0)
        {
            if (s == null) return;
            try
            {
                if (PanelsModel.IsPiece(s)) { into.Add(s); return; }
                if (depth < 4 && s.Type == cdrShapeType.cdrGroupShape)
                    foreach (Shape c in s.Shapes) PiecesIn(c, into, depth + 1);
            }
            catch { }
        }

        private static bool _rememberQueued;
        private static int _closingAt = int.MinValue;

        // one deferred note after the current CorelDRAW notification has finished
        private static void RememberSoon()
        {
            if (_rememberQueued || !On) return;
            _rememberQueued = true;
            try
            {
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    _rememberQueued = false;
                    if (_busy || (_timer?.IsEnabled ?? false)) return;
                    Safe("note", Remember);
                }));
            }
            catch { _rememberQueued = false; }
        }

        private static DispatcherTimer _later;
        private static void RememberLater()
        {
            try
            {
                if (_later == null)
                {
                    _later = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(1100) };
                    _later.Tick += (o, e) => { _later.Stop(); RememberSoon(); };
                }
                _later.Stop(); _later.Start();
            }
            catch { }
        }

        /// <summary>Notes the widths of the selected panel pieces that carry no tag (older panels), before they are resized.</summary>
        private static void Remember()
        {
            _notes.Clear();
            _noteDoc = null;
            // a drawing closed a moment ago: CorelDRAW may still be tearing it down (or making the next one)
            if (unchecked(Environment.TickCount - _closingAt) < 1000) { RememberLater(); return; }
            var d = Active;
            if (d == null || !On) return;
            ShapeRange range = null;
            try { range = d.SelectionRange; } catch { }
            if (range == null || range.Count == 0 || range.Count > 60) return;
            // quick look first: only switch the drawing's units when a panel piece is selected
            var any = new List<Shape>();
            try { foreach (Shape s in range) { PiecesIn(s, any); if (any.Count > 0) break; } } catch { return; }
            if (any.Count == 0) return;
            InInches(d, () =>
            {
                var pieces = new List<Shape>();
                foreach (Shape s in range) PiecesIn(s, pieces);
                if (pieces.Count == 0) return 0;
                _noteDoc = d;
                List<PanelUnit> units = null;
                foreach (var p in pieces)
                {
                    var n = new Note { Width = PanelsModel.KeptWidth(p) ?? PanelsModel.LineWidth(p) };
                    var kind = PanelsModel.PieceOf(p);
                    if (kind == "ring" && PanelsModel.RingSpec(p, default(PanelBox), false) == null)
                    {
                        units = units ?? PanelsModel.UnitsNear(p);
                        var u = units?.FirstOrDefault(x => x.Rings.Any(r => r.StaticID == p.StaticID));
                        if (u != null) n.Ring = PanelsModel.MeasureRing(p, u.Box);
                    }
                    else if (kind == "outline" && PanelsModel.Edges(p, false) == null) n.Edges = PanelsModel.Edges(p);
                    _notes[p.StaticID] = n;
                }
                return 0;
            });
        }

        private static void OnTransformed(Document d, Shape s)
        {
            if (_busy || d == null || !On) return;
            if (_pending != null && !DocumentEvents.Same(_pending, d)) _changed.Clear();
            _pending = d;
            _changed.Add(s);
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
                _timer.Tick += (o, e) =>
                {
                    if (MouseDown()) return;   // still dragging
                    _timer.Stop();
                    var doc = _pending;
                    var shapes = _changed.ToList();
                    _pending = null;
                    _changed.Clear();
                    if (doc != null) Safe("resize", () => Process(doc, shapes));
                    Safe("note", Remember);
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

        private sealed class Work
        {
            public readonly List<(Shape Panel, Shape Ring, PanelRingSpec Spec)> Rings = new List<(Shape, Shape, PanelRingSpec)>();
            public readonly List<(Shape Outline, List<double> Edges)> Outlines = new List<(Shape, List<double>)>();
            public readonly List<(Shape S, double Width)> Widths = new List<(Shape, double)>();
            // sunk panels stretched or moved by hand: their shadow is cut again (review, round 6, 2026-12-09)
            public readonly List<(int Id, Shape Panel)> Shadows = new List<(int, Shape)>();
            public bool Any => Rings.Count + Outlines.Count + Widths.Count + Shadows.Count > 0;
        }

        private static void Process(Document d, List<Shape> changed)
        {
            if (_busy || !On || !DocumentEvents.Same(d, Active)) return;
            bool noted = _noteDoc != null && DocumentEvents.Same(_noteDoc, d);
            var work = InInches(d, () =>
            {
                var w = new Work();
                var pieces = new List<Shape>();
                foreach (var s in changed) PiecesIn(s, pieces);
                if (pieces.Count == 0) return w;
                var ids = new HashSet<int>();
                foreach (var p in pieces) { try { ids.Add(p.StaticID); } catch { } }
                var units = PanelsModel.UnitsNear(pieces[0]) ?? new List<PanelUnit>();
                var seen = new HashSet<int>();

                Note NoteOf(Shape s)
                {
                    if (!noted) return null;
                    try { return _notes.TryGetValue(s.StaticID, out var n) ? n : null; } catch { return null; }
                }
                void Width(Shape s)
                {
                    if (!seen.Add(s.StaticID) || PanelsModel.Locked(s)) return;
                    double? want = PanelsModel.KeptWidth(s) ?? NoteOf(s)?.Width;
                    double? now = PanelsModel.LineWidth(s);
                    if (want.HasValue && now.HasValue && Math.Abs(want.Value - now.Value) > 1e-5) w.Widths.Add((s, want.Value));
                }

                foreach (var u in units)
                {
                    bool touched = ids.Contains(u.Panel.StaticID) || u.Rings.Any(r => ids.Contains(r.StaticID));
                    if (!touched) continue;
                    if (!PanelsModel.Locked(u.Panel) && PanelsBuilder.ShadowStale(u.Panel)) w.Shadows.Add((u.Panel.StaticID, u.Panel));
                    if (u.Type == "outline")
                    {
                        var edges = PanelsModel.Edges(u.Panel, false) ?? NoteOf(u.Panel)?.Edges;
                        if (edges != null && edges.Count > 0 && !PanelsModel.Locked(u.Panel)
                            && !PanelsModel.EdgesFit(u.Panel, edges))
                        {
                            w.Outlines.Add((u.Panel, edges));
                            seen.Add(u.Panel.StaticID);   // its width is set when it is made again
                        }
                        else Width(u.Panel);
                        continue;
                    }
                    Width(u.Panel);
                    foreach (var r in u.Rings)
                    {
                        var spec = PanelsModel.RingSpec(r, u.Box, false) ?? NoteOf(r)?.Ring;
                        if (spec == null || PanelsModel.Locked(r)) { Width(r); continue; }
                        if (!PanelsModel.RingFits(r, u.Box, spec)) w.Rings.Add((u.Panel, r, spec));
                    }
                }
                // a marked panel or piece resized on its own (no unit found for it)
                foreach (var p in pieces) Width(p);
                return w;
            });
            if (!work.Any) return;

            _busy = true;
            try
            {
                var selected = new HashSet<int>();
                try { foreach (Shape s in d.SelectionRange) selected.Add(s.StaticID); } catch { }
                ToolKit.Run("Keep panel line width", doc =>
                {
                    var reselect = new List<Shape>();
                    var remade = new Dictionary<int, Shape>();   // a cutting outline made again: old id -> new shape
                    foreach (var (s, width) in work.Widths) PanelsModel.KeepWidth(s, width);
                    foreach (var (outline, edges) in work.Outlines)
                    {
                        try
                        {
                            int oldId = outline.StaticID;
                            bool was = selected.Contains(oldId);
                            var made = PanelsModel.RefitOutline(outline, edges);
                            if (made != null) remade[oldId] = made;
                            if (was) reselect.Add(made);
                        }
                        catch (Exception ex) { Log.Write("panels: cutting outline not rebuilt: " + ex.Message); }
                    }
                    foreach (var (panel, ring, spec) in work.Rings)
                    {
                        try
                        {
                            bool was = selected.Contains(ring.StaticID);
                            var made = PanelsModel.RebuildRing(panel, ring, spec);
                            if (was) reselect.Add(made);
                        }
                        catch (Exception ex) { Log.Write("panels: line not rebuilt: " + ex.Message); }
                    }
                    // after the outlines are made again: a cutting outline remade above is found again by its panel id
                    foreach (var (id, panel) in work.Shadows)
                    {
                        var now = remade.TryGetValue(id, out var made) ? made : panel;
                        PanelsBuilder.RemakeShadow(now);   // never throws: a shadow not made is only logged
                    }
                    foreach (var s in reselect) { try { s.AddToSelection(); } catch { } }
                });
                Log.Write("panels: kept line width (" + work.Rings.Count + " lines, " + work.Outlines.Count + " cutting outlines, " + work.Widths.Count + " outline widths, " + work.Shadows.Count + " shadows)");
            }
            finally { _busy = false; }
        }
    }
}
