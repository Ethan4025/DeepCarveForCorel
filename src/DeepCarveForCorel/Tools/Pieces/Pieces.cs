using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Granite pieces (die, base, margin, vases, slants...): snapping a moved piece onto the piece below it,
    /// light gray joint lines where pieces touch, and the lettering, art and pieces on a piece moving with it.
    /// The rules are in <see cref="PiecesGeometry"/>; this class reads the drawing and reacts to moves.
    ///
    /// How a move is seen: when the selection changes, the selected shapes' boxes (and, when a piece is selected,
    /// what rides on what) are noted. CorelDRAW then tells us a shape moved (once per shape, when the mouse is let
    /// go or a nudge is done); a moment later (once the gesture is over) the selection is compared with the note:
    /// all moved by the same amount and none resized or turned = a move. The follow-up (riders, snapping, joint
    /// lines) is ONE undo step after the user's own move. Our own tools turn CorelDRAW's events off while they
    /// work, so they are not seen (the note is taken again when a tool finishes: DocumentEvents.ToolFinished).
    /// Undo is recognised by what our follow-up left behind: a move that exactly reverses the last move counts as
    /// Undo only when that follow-up has already been undone (riders, joint lines or the snap no longer as we left
    /// them). Nudging a piece back and forth is a real move each time, and its riders follow.
    /// Joint lines live on a locked "Joint lines" layer of the page, so they cannot be picked or dragged by accident;
    /// deleting a piece removes its joint lines, and a pasted or duplicated piece gets them.
    /// </summary>
    public static partial class Pieces
    {
        /// <summary>On a shape: "1" = a granite piece (marked by hand), "0" = not a piece. Absent = decided automatically.</summary>
        public const string PieceTag = "DeepCarvePiece";
        /// <summary>On a joint line drawn here: "1". Joint lines are part of the picture but never of a plot or cut file.</summary>
        public const string JointTag = "DeepCarveJoint";
        /// <summary>The proof info bar (never rides on a piece).</summary>
        public const string ProofInfoTag = "DeepCarveProofInfo";
        /// <summary>On a joint line: "idA,idB", the StaticIDs of the two pieces it lies between.</summary>
        private const string JointOfTag = "DeepCarveJointOf";
        /// <summary>The page layer that holds the joint lines (kept locked).</summary>
        public const string JointLayerName = "Joint lines";

        internal const string SnapKey = "shapes.pieces-snap";
        internal const string DistanceKey = "shapes.pieces-snap-distance";
        internal const string CenterKey = "shapes.pieces-center";
        internal const string JointsKey = "shapes.pieces-joints";
        internal const string RideKey = "shapes.pieces-move";

        /// <summary>Joint line: 0.5 pt, 20% gray.</summary>
        private const double JointWidth = 0.5 / 72.0;
        private const int JointK = 20;

        /// <summary>True for a joint line drawn between touching pieces. Plot pages and cut exports must leave these out
        /// (they also carry DeepCarvePlot = "omit", so the plot page already skips them).</summary>
        public static bool IsJoint(Shape s)
        {
            if (s == null) return false;
            return ToolKit.GetTag(s, JointTag) != null;
        }

        // settings: on/off (true/false or 1/0, read by ToolSettings.Switch), on unless turned off. Explicit fallbacks:
        // this runs while the tool list loads. Reading never touches the toolbar; SnapOn does.
        internal static bool On(string key) => ToolSettings.Switch(key, true);

        /// <summary>Snap together on or off; the Snap together caption is brought up to date with it (the setting can
        /// also be changed on the Settings page or in the shop file).</summary>
        internal static bool SnapOn()
        {
            bool on = On(SnapKey);
            PiecesTools.ShowSnap(on);
            return on;
        }

        internal static double Distance => Math.Max(0, ToolSettings.Number(DistanceKey, 1.0));
        private static bool AnyOn => SnapOn() || On(RideKey) || On(JointsKey);

        // ------------------------------------------------------------------ reading the drawing

        private sealed class Entry
        {
            public Shape S;
            public PieceItem Item;
            public bool Locked;     // locked shape, or on a locked / master layer: never moved
            public Layer Layer;
        }

        private sealed class Scan
        {
            public readonly List<Entry> Entries = new List<Entry>();
            public readonly Dictionary<int, Entry> ById = new Dictionary<int, Entry>();
            public readonly List<(Shape S, PieceJoint J)> Joints = new List<(Shape, PieceJoint)>();
            public HashSet<int> Pieces;
            public Dictionary<int, int> Owner;
            public List<PieceItem> Items => Entries.Select(e => e.Item).ToList();
            public List<PieceItem> PieceItems => Entries.Where(e => Pieces.Contains(e.Item.Id)).Select(e => e.Item).ToList();
        }

        private static PieceBox BoxOf(Shape s)
        {
            double x, y, w, h;
            s.GetBoundingBox(out x, out y, out w, out h);
            return PieceBox.FromXYWH(x, y, w, h);
        }

        /// <summary>What a top-level shape is; null when it takes no part at all (a stone preview). The one rule, shared
        /// with the other piece readers: <see cref="PieceKinds.KindOf"/>.</summary>
        private static PieceKind? KindOf(Shape s) => PieceKinds.KindOf(s);

        private static bool Skip(Shape s)
        {
            try
            {
                if (s.Type == cdrShapeType.cdrGuidelineShape) return true;
                if (ToolKit.GetTag(s, ProofInfoTag) != null) return true;
            }
            catch { return true; }
            return false;
        }

        /// <summary>Every top-level shape of the page's visible layers, in inches (the caller sets the units).</summary>
        private static Scan Read(Document d, Page page)
        {
            var scan = new Scan();
            int z = 0;
            foreach (Layer l in page.Layers)
            {
                bool lockedLayer, jointLayer = IsJointLayer(l);
                try
                {
                    // the joint lines' own layer is read even when hidden or locked (only its joint lines count)
                    if (!jointLayer && (l.IsSpecialLayer || !l.Visible || ShapesPreview.IsPreviewLayer(l))) continue;
                    lockedLayer = !l.Editable || l.Master;
                }
                catch { continue; }
                foreach (Shape s in l.Shapes)
                {
                    z--;   // the first shape of a layer is the front one
                    try
                    {
                        if (IsJoint(s)) { scan.Joints.Add((s, JointOf(s))); continue; }
                        if (jointLayer) continue;
                        if (Skip(s)) continue;
                        var kind = KindOf(s);
                        if (kind == null) continue;
                        bool locked = lockedLayer;
                        try { locked |= s.Locked; } catch { }
                        var e = new Entry { S = s, Item = new PieceItem(s.StaticID, BoxOf(s), kind.Value, z, PieceRoles.LevelOf(s)), Locked = locked, Layer = l };
                        if (scan.ById.ContainsKey(e.Item.Id)) continue;
                        scan.Entries.Add(e);
                        scan.ById[e.Item.Id] = e;
                    }
                    catch (Exception ex) { Log.Write("pieces: shape not read: " + ex.Message); }
                }
            }
            var items = scan.Items;
            scan.Pieces = PiecesGeometry.Classify(items);
            scan.Owner = PiecesGeometry.Owners(items, scan.Pieces);
            return scan;
        }

        /// <summary>The StaticIDs of the granite pieces on a page (top-level shapes: stone shape builder parts, marked pieces,
        /// granite shapes not riding on a larger piece). Only relative sizes are compared, so the document's units don't
        /// matter. Used by EngravingByColor so a die given Polished never gets the color table's cut type. Empty on a failure.</summary>
        internal static HashSet<int> PieceIds(Document d, Page page)
        {
            try { return Read(d, page).Pieces ?? new HashSet<int>(); }
            catch (Exception ex) { Log.Write("pieces: pieces not read: " + ex.Message); return new HashSet<int>(); }
        }

        private static PieceJoint JointOf(Shape s)
        {
            var b = BoxOf(s);
            return b.W >= b.H ? new PieceJoint { X1 = b.L, Y1 = b.CY, X2 = b.R, Y2 = b.CY }
                              : new PieceJoint { X1 = b.CX, Y1 = b.B, X2 = b.CX, Y2 = b.T };
        }

        private static T InInches<T>(Document d, Func<T> read)
        {
            var unit = d.Unit;
            try { d.Unit = cdrUnit.cdrInch; return read(); }
            finally { try { d.Unit = unit; } catch { } }
        }

        // ------------------------------------------------------------------ joint lines

        /// <summary>
        /// Makes the page's joint lines match the pieces (none when joint lines are off). Inches; call inside
        /// <see cref="ToolKit.Run"/>. Returns how many joint lines the page has afterwards.
        /// </summary>
        private static int RedrawJoints(Document d, Page page, bool force = false)
        {
            var scan = Read(d, page);
            var want = On(JointsKey) ? PiecesGeometry.Joints(scan.PieceItems) : new List<PieceJoint>();
            if (!force && PiecesGeometry.SameJoints(want, scan.Joints.Select(j => j.J).ToList())) return want.Count;
            return EditJoints(page, scan.Joints.Select(j => j.S).ToList(), want);
        }

        private static bool IsJointLayer(Layer l)
        {
            try { return l != null && !l.Master && l.Name == JointLayerName; } catch { return false; }
        }

        /// <summary>The page's joint line layer (made, on top, when <paramref name="create"/>); null when there is none.</summary>
        private static Layer JointLayer(Page page, bool create)
        {
            Layer l = null;
            try { l = page.Layers.Find(JointLayerName); } catch { }
            if (l != null && !IsJointLayer(l)) l = null;
            if (l == null && create)
            {
                Layer active = null;
                try { active = page.ActiveLayer; } catch { }
                l = page.CreateLayer(JointLayerName);
                try { l.Printable = true; l.Visible = true; } catch { }
                // drawing goes on where it was, never on the locked joint layer
                if (active != null) { try { active.Activate(); } catch { } }
            }
            return l;
        }

        /// <summary>
        /// Removes these joint lines and draws these ones on the page's locked joint layer (unlocked only while this
        /// runs). Inches; inside <see cref="ToolKit.Run"/>. Returns how many were drawn.
        /// </summary>
        private static int EditJoints(Page page, IList<Shape> remove, IList<PieceJoint> add)
        {
            var layer = JointLayer(page, add.Count > 0);
            if (layer != null) { try { layer.Editable = true; } catch { } }
            int made = 0;
            try
            {
                foreach (var s in remove)
                {
                    try { s.Delete(); } catch (Exception ex) { Log.Write("pieces: joint line not removed: " + ex.Message); }
                }
                if (layer == null) return 0;
                foreach (var j in add)
                {
                    try
                    {
                        var line = layer.CreateLineSegment(j.X1, j.Y1, j.X2, j.Y2);
                        line.Outline.SetProperties(JointWidth, Color: ToolKit.Gray(JointK));
                        try { line.Outline.ScaleWithShape = false; } catch { }
                        try { line.Name = "Joint line"; } catch { }
                        ToolKit.SetTag(line, JointTag, "1");
                        ToolKit.SetTag(line, JointOfTag, j.A + "," + j.B);
                        ToolKit.SetTag(line, PlotDraw.Tag, "omit");
                        made++;
                    }
                    catch (Exception ex) { Log.Write("pieces: joint line not drawn: " + ex.Message); }
                }
                return made;
            }
            finally
            {
                // locked: a click on the die / base seam picks the piece, never the hairline
                if (layer != null) { try { layer.Editable = false; } catch { } }
            }
        }

        /// <summary>True when a piece this joint line was drawn for is gone (deleted, or no longer a piece).
        /// Joint lines from before this was recorded are left alone.</summary>
        private static bool Orphan(Shape joint, Scan scan, Page page)
        {
            var of = ToolKit.GetTag(joint, JointOfTag);
            if (string.IsNullOrEmpty(of)) return false;
            foreach (var part in of.Split(','))
            {
                if (!int.TryParse(part, out var id)) return false;
                if (scan.Pieces.Contains(id)) continue;
                if (scan.ById.ContainsKey(id)) return true;          // still there but no longer a piece
                Shape found = null;
                try { found = page.FindShape(StaticID: id); } catch { }
                if (found == null) return true;                      // deleted (a piece on a hidden layer is still found)
            }
            return false;
        }

        // ------------------------------------------------------------------ the tools

        /// <summary>"Mark as granite piece" ("1") / "Not a piece" ("0"); Ctrl clears the mark (decided automatically again).</summary>
        internal static void Mark(ToolArgs a, string value, string undoName)
        {
            var sel = ToolKit.Selection(1, "Select the shape first.");
            _busy = true;
            try
            {
                ToolKit.Run(undoName, d =>
                {
                    foreach (Shape s in sel) if (!IsJoint(s)) ToolKit.SetTag(s, PieceTag, a.Ctrl ? null : value);
                    RedrawJoints(d, d.ActivePage);
                });
            }
            finally { _busy = false; }
            Note(ToolKit.Doc);
        }

        /// <summary>
        /// Runs a tool that draws granite pieces (Import Monu-Cad) as ONE undo step, with CorelDRAW's events off and the
        /// piece watcher quiet while it draws; the page's joint lines are redrawn inside the same step, and the watcher
        /// takes the new pieces in once, afterwards. The same pattern as <see cref="Mark"/>.
        /// </summary>
        internal static void RunQuiet(string undoName, Action<Document> work)
        {
            _busy = true;
            try { ToolKit.Run(undoName, d => { work(d); RedrawJoints(d, d.ActivePage); }); }
            finally { _busy = false; }
            Note(ToolKit.Doc);
        }

        /// <summary>"Redraw joint lines": draws them again on this page (removes them when joint lines are off).</summary>
        internal static void Redraw(ToolArgs a)
        {
            int n = 0;
            _busy = true;
            try { ToolKit.Run("Joint lines", d => { n = RedrawJoints(d, d.ActivePage, force: true); }); }
            finally { _busy = false; }
            Note(ToolKit.Doc);
            if (n == 0 && On(JointsKey))
                throw new ToolStop("No granite pieces touch on this page. A piece is a part of a stone from the Shape Builder, a shape with granite on it, or a shape marked with Mark as granite piece.");
        }

        /// <summary>Turns snapping on or off. Returns the new state.</summary>
        internal static bool ToggleSnap()
        {
            bool on = !On(SnapKey);
            ToolSettings.SetSwitch(SnapKey, on);
            PiecesTools.ShowSnap(on);
            return on;
        }
    }
}
