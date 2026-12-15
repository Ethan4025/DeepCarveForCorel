using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// The face designs read as VECTORS for the 3D views (owner, 2026-12-09: "It crashed when I tried to put text on the
    /// tablet"; the 21:02 marker "after-copy-outline|main.front|sb-auto": CorelDRAW closed right after the automatic refresh
    /// made a temporary document of the design with Proof3DArt). Nothing of CorelDRAW is changed or made here: no document,
    /// no export, no page switch, no selection, no events switched off. (The hosts read inside ToolKit.Look, which sets
    /// the drawing's unit to inches while they read when it is not inches already, and puts it back; marked vec-unit.) Each design shape is only read where
    /// it is: its path (Curve.GetCurveInfo; DisplayCurve for text and the other shapes, never converted), its fill, outline
    /// and transparency, and its cut class from its tags (Proof3DCarve.FactsOf, Classify). The page draws the picture and the
    /// carving mask itself (ui\proof3d\p3-vec.js). What cannot be read (pictures, PowerClips, effect groups, untagged texture
    /// fills) is counted in "skipped": the page shows that face flat (owner, 2026-12-10: with no note and no button; the log says why)
    /// Each kind of CorelDRAW call runs under a crash marker (Proof3DSteps, method vec-auto or vec-user): vec-box, vec-design,
    /// vec-text (before the first text's DisplayCurve of a face), vec-classes, vec-done. A crash in one turns the vector
    /// reading off on this PC (Proof3DSteps.SafeVector) with a note.
    /// Owner test 2026-12-09 (21:38-21:42, a plain Family name on a face page not in front was shown flat as "a picture, a
    /// PowerClip or an effect"): live text has no drawn curve, so lettering is read by TextPath: where it measures (its face
    /// page in front, else its linked copy on the stone's page in front, SbLinks, moved back by the link's offset), its drawn
    /// curve if CorelDRAW gives one, else its letters built from its font (FaceText) and used only when their box is
    /// CorelDRAW's box of it; else the text is skipped with its own reason. A shape that gives nothing on a face page not in
    /// front is read from its linked copy the same way. The way used is logged once a session (vec-twin, vec-text-data,
    /// vec-text-box are markers too).
    /// The pure part is <see cref="FaceVectorPure"/> (FaceVectorSelfTest).
    /// </summary>
    internal static class FaceVector
    {
        // said once a CorelDRAW session: the things still to be seen on a real drawing (design 2026-12-09)
        private static bool _toldBack, _toldFront;

        /// <summary>A text longer than this is not read (its curve is made in one call the time limit cannot stop).</summary>
        internal const int MaxTextChars = 600;

        /// <summary>
        /// Every face of <paramref name="marks"/> read as vectors. -> { token: null, faces: [{ stone, key, label, face: [w, h],
        /// vec }], notes, asked, skipped }, the same shape as Proof3DArt.Export's answer. Call inside ToolKit.Look, after
        /// Proof3DSteps.GateNow and CheckLastRun. <paramref name="who"/>: "sb" or "p3" (the log line).
        /// </summary>
        public static object Faces(Document d, List<Proof3DStone.FaceMark> marks, string who, bool user, bool owned = false)
        {
            // owned (crash review 2026-12-09): the host already began the marker (Proof3DSteps.Begin, method vec-auto or vec-user)
            // round its whole read, the unit change and the stones' read included, and ends it itself
            var faces = new List<object>();
            var notes = new List<string>();
            var asked = new List<string>();
            var skipped = new List<Proof3DArt.SkipNote>();
            var said = new List<string>();
            if (Proof3DArt.Exporting) return new { busy = true, wait = "busy" };
            bool carve = false;
            try { carve = Proof3DCarve.On; } catch { }
            if (carve) Proof3DCarve.LogAssumptions();
            var app = ToolKit.App;
            double k = 1;
            Proof3DArt.Exporting = true;
            if (!owned) Proof3DSteps.Begin(user ? "vec-user" : "vec-auto");
            notes.AddRange(Proof3DSteps.Notes());
            var budget = new FaceVectorPure.Budget();
            var granites = new Dictionary<string, JToken>(StringComparer.Ordinal);
            var ctx = new ReadCtx(d);
            int read = 0, flat = 0;
            try
            {
                // the drawing's unit, read once and never set here (inside ToolKit.Look it is inches, so k is 1 there)
                Proof3DSteps.Mark("vec-box", "");
                try { k = app.ConvertUnits(1, d.Unit, cdrUnit.cdrInch); } catch { k = 1; }
                if (!(k > 0) || double.IsInfinity(k)) k = 1;
                foreach (var fm in marks ?? new List<Proof3DStone.FaceMark>())
                {
                    var face = fm.Face; var page = fm.Page;
                    asked.Add(face.Key);
                    if (!fm.HasDesign) { skipped.Add(new Proof3DArt.SkipNote { key = face.Key, label = face.Label, reason = "has no design" }); continue; }
                    if (budget.CallOut || faces.Count >= Proof3DArt.MaxFaces)
                    {
                        said.Add(face.Key + " (over the live view's limit)");
                        // correctness review 2026-12-09: the face's own size, so the page shows it flat with the "too detailed"
                        // note and the picture button (a 0 x 0 face was dropped as "does not match the stone")
                        faces.Add(Face(face, face.W, face.H, FaceVectorPure.Payload(Nz(face.W), Nz(face.H), null, null, null, true)));
                        flat++;
                        continue;
                    }
                    budget.StartFace();
                    // the face's box: its outline's sub-paths (they measure on a page not in front, Proof3DArt.Boxes)
                    Proof3DSteps.Mark("vec-box", face.Key);
                    var outline = Proof3DArt.Outline(page, face.Key);
                    if (outline == null) { said.Add(face.Key + " (no face outline)"); notes.Add("The " + face.Label + " page has no face outline, so its design is left off."); continue; }
                    List<double[]> boxes;
                    try { boxes = Proof3DArt.Boxes(outline).Select(b => b.Select(v => v * k).ToArray()).ToList(); }
                    catch (Exception ex)
                    {
                        // crash review 2026-12-09: only this face is lost, not every face of the call
                        Log.Write("3d vectors: the " + face.Label + " face outline was not measured (" + ex.GetType().Name + ")");
                        said.Add(face.Key + " (outline not measured)");
                        notes.Add("The " + face.Label + " face outline could not be measured, so its design is left off.");
                        continue;
                    }
                    bool zero = boxes.All(b => Math.Abs(b[2] - b[0]) < 1e-9 && Math.Abs(b[3] - b[1]) < 1e-9);
                    var box = zero ? null : Proof3DArt.FaceBox(boxes, face.W, face.H);
                    if (zero)
                    {
                        // a page not in front measuring 0 x 0: its vectors are not trusted either
                        if (!_toldBack) { _toldBack = true; Log.Write("3d vectors: the " + face.Label + " face outline measured 0 x 0 (page in front: " + (InFront(d, page) ? "yes" : "no") + "; said once a session)"); }
                        faces.Add(Face(face, face.W, face.H, FaceVectorPure.Payload(Nz(face.W), Nz(face.H), null, null, new Dictionary<string, int> { ["back"] = 1 }, false)));
                        said.Add(face.Key + " (outline 0 x 0)");
                        flat++;
                        continue;
                    }
                    if (box == null)
                    {
                        said.Add(face.Key + " (page does not fit its face)");
                        notes.Add("The " + face.Label + " page no longer fits its face, so its design is left off. Update the face pages from the Shape Builder.");
                        continue;
                    }
                    double ox = box[0], oy = box[1], ow = box[2], oh = box[3];
                    var vec = ReadFace(d, page, face, ox, oy, ow, oh, k, carve, budget, granites, ctx, out var why);
                    var sk = vec["skipped"] as JObject;
                    bool isFlat = (sk != null && sk.Count > 0) || (bool)vec["partial"];
                    if (isFlat) { flat++; said.Add(face.Key + " (" + why + ")"); }
                    read++;
                    faces.Add(Face(face, ow, oh, vec));
                }
                Proof3DSteps.Mark("vec-done", "");
            }
            finally
            {
                Proof3DArt.Exporting = false;
                if (!owned) Proof3DSteps.End();
            }
            Log.Write((who == "p3" ? "3d proof" : "shape builder 3d") + ": " + read + " face design(s) read as vectors (" + (user ? "user" : "auto") + ", "
                + budget.Shapes + " shapes, " + budget.Nodes + " points" + (flat > 0 ? ", " + flat + " flat" : "") + (carve ? "" : ", carving off") + ")"
                + "; asked " + (asked.Count > 0 ? string.Join(",", asked) : "none")
                + (said.Count > 0 ? "; " + string.Join(", ", said) : ""));
            return new { token = (string)null, faces, notes, asked, skipped };
        }

        private static double Nz(double v) => double.IsNaN(v) ? 0 : v;

        private static object Face(Proof3DArt.FaceSeen face, double w, double h, JObject vec) => new
        {
            stone = face.Stone, key = face.Key, label = face.Label,
            face = new[] { Math.Round(Nz(w), 4), Math.Round(Nz(h), 4) },
            vec
        };

        private static bool InFront(Document d, Page p)
        {
            try { return d.ActivePage != null && p != null && d.ActivePage.Index == p.Index; } catch { return false; }
        }

        /// <summary>One leaf of a design: the shape and the groups round it (outermost first).</summary>
        private sealed class Leaf { public Shape S; public List<Shape> Chain; public bool Text; }

        /// <summary>
        /// One face's design read in place: its top shapes back to front (layers from the bottom up), each group's shapes back
        /// to front, every leaf's path, fill, outline and class. -> the face's vector answer (FaceVectorPure.Payload); why:
        /// the words for the log when it is shown flat.
        /// </summary>
        private static JObject ReadFace(Document d, Page page, Proof3DArt.FaceSeen face, double ox, double oy, double ow, double oh, double k, bool carve,
            FaceVectorPure.Budget budget, Dictionary<string, JToken> granites, ReadCtx ctx, out string why)
        {
            why = null;
            var skipped = new Dictionary<string, int>(StringComparer.Ordinal);
            void Skip(string kind) { skipped[kind] = (skipped.TryGetValue(kind, out var n) ? n : 0) + 1; }
            var said = new Proof3DCarve.Said(face.Label);
            Proof3DSteps.Mark("vec-design", face.Key);
            var design = Proof3DArt.Design(page);
            var leaves = new List<Leaf>();
            // crash review 2026-12-09: the leaves are counted while they are listed (a group of thousands is not listed whole)
            int cap = 2 * budget.MaxShapes;
            foreach (var top in BackToFront(page, design))
            {
                if (leaves.Count >= cap) break;
                Walk(top, new List<Shape>(), leaves, Skip, 0, cap);
            }
            // shape carving (owner 2026-12-15): the carve areas, heatmaps and blast stages are never drawn on the stone (and a
            // heatmap is no picture that shows the face flat): the page carves the heatmaps instead (ShapeCarve.HeatFor)
            List<object> heat = null;
            {
                var carveParts = new List<Shape>();
                try { heat = ShapeCarve.HeatFor(leaves.Select(l => l.S), ox, oy, k, carveParts, Proof3DArt.UrlPrefix); }
                catch (Exception ex) { said.Once("its shape carving was not read", ex); }
                if (carveParts.Count > 0) leaves = leaves.Where(l => !carveParts.Contains(l.S)).ToList();
                if (!carve) heat = null;
            }
            var shapes = new List<FaceVectorPure.VShape>();
            var kept = new List<Leaf>();
            bool partial = leaves.Count >= cap, anySize = false;
            bool faceFront = InFront(d, page);
            foreach (var leaf in leaves)
            {
                // crash review 2026-12-09: the limits are checked before each shape, also after shapes that were skipped
                if (budget.Out || budget.CallOut) { partial = true; break; }
                var s = leaf.S;
                bool visible = true;
                try { visible = s.Visible; } catch { }
                if (!visible) continue;
                cdrShapeType t = cdrShapeType.cdrNoShape;
                try { t = s.Type; } catch { }
                if (t == cdrShapeType.cdrBitmapShape) { Skip("bitmap"); continue; }
                if (t == cdrShapeType.cdrOLEObjectShape || t == cdrShapeType.cdrEPSShape || t == cdrShapeType.cdrMeshFillShape || t == cdrShapeType.cdrSymbolShape
                    || t == cdrShapeType.cdr3DObjectShape || t == cdrShapeType.cdrGuidelineShape) { Skip("shape"); continue; }
                bool text = t == cdrShapeType.cdrTextShape;
                FaceVectorPure.El[] els = null;
                string way = null;
                if (text)
                {
                    // owner test 2026-12-09: lettering is read by TextPath (its drawn curve where CorelDRAW gives one, else
                    // built from its font and checked against CorelDRAW's own box), never said to be a picture or an effect
                    els = TextPath(d, page, face, leaf, ctx, faceFront, ox, oy, ow, oh, k, budget, said, out var kind, out var tooBig, out way);
                    if (tooBig) { partial = true; continue; }
                    if (els == null) { Skip(kind ?? "text"); continue; }
                }
                else
                {
                    CurveElement[] info = null;
                    try
                    {
                        if (t == cdrShapeType.cdrCurveShape) info = s.Curve?.GetCurveInfo();
                        else
                        {
                            Curve dc = null;
                            try { dc = s.DisplayCurve; info = dc?.GetCurveInfo(); }
                            finally { Proof3DArt.Release(dc); }   // a new curve made by this call (never the shape's own)
                        }
                    }
                    catch (Exception ex) { said.Once("a shape's outline was not read (" + t + ")", ex); info = null; }
                    els = Els(info);
                    way = "own";
                    // owner test 2026-12-09: a shape on a face page not in front that gave nothing (or 0 x 0) is read from its
                    // linked copy on the stone's page when that page is in front (it measures there), moved back onto the face
                    if (!faceFront && (els == null || !HasSize(els)))
                    {
                        var tw = ctx.TwinLeaf(face, page, leaf, said, budget);
                        // crash review 2026-12-09: the copy's curve is read under vec-twin too
                        var got = tw.Shape == null ? null : InTwin(face.Key, () => ReadCurve(tw.Shape, t, said));
                        if (got != null && HasSize(got))
                        {
                            var moved = FaceText.Shift(got, tw.Dx, tw.Dy);
                            if (FaceText.Inside(FaceText.Box(moved), k, ox, oy, ow, oh)) { els = moved.ToArray(); way = "linked copy"; }
                            else TellOnce("twin-off", "3d vectors: a " + face.Label + " shape's linked copy on the stone's page does not land on its face when moved back; it is not used (said once a session)");
                        }
                    }
                    if (els == null || els.Length == 0) { Skip("shape"); continue; }
                }
                if (!budget.Spend(els.Length)) { partial = true; break; }
                var pb = FaceVectorPure.Box(els);
                if (pb != null && (pb[2] - pb[0] > 1e-9 || pb[3] - pb[1] > 1e-9)) anySize = true;
                if (way != null && way != "own")
                    TellOnce("way|" + way, "3d vectors: a " + (text ? "text" : "shape") + " of the " + face.Label + " design was read " + WayWords(way) + " (" + els.Length + " points, "
                        + (pb == null ? "no box" : Math.Round((pb[2] - pb[0]) * k, 3) + " x " + Math.Round((pb[3] - pb[1]) * k, 3) + " in")
                        + "; its face page in front: " + (faceFront ? "yes" : "no") + "; said once a session for each way)");
                var vs = new FaceVectorPure.VShape { d = FaceVectorPure.PathData(els, ox, oy, k) };
                // correctness review 2026-12-09: a font's letters fill by the nonzero rule (overlapping strokes of script
                // fonts are not holes)
                if (text) { vs.rule = "nonzero"; vs.text = true; }
                try { vs.src = s.StaticID; } catch { }
                if (string.IsNullOrEmpty(vs.d)) { Skip(text ? "text" : "shape"); continue; }
                Paint(s, vs, k, granites, said, Skip);
                shapes.Add(vs);
                kept.Add(leaf);
            }
            if (shapes.Count > 0 && !anySize)
            {
                // every path 0 x 0: CorelDRAW gave no real geometry (a page not in front?): nothing of it is trusted
                Skip("back");
                shapes.Clear(); kept.Clear();
            }
            if (!_toldFront && shapes.Count > 0 && !InFront(d, page))
            {
                _toldFront = true;
                Log.Write("3d vectors: the " + face.Label + " design (page not in front) gave real geometry (" + shapes.Count + " shapes; said once a session)");
            }
            // the cut classes (tags and fills only): one marker for them all
            List<object> classes = null;
            List<string> open = null;
            if (carve && kept.Count > 0)
            {
                Proof3DSteps.Mark("vec-classes", face.Key);
                var ids = new Proof3DCarve.Ids();
                for (int i = 0; i < kept.Count; i++)
                {
                    Proof3DCarve.Facts facts;
                    try { facts = Proof3DCarve.FactsOf(kept[i].S, kept[i].Chain, said); }
                    catch (Exception ex) { said.Once("a shape's tags were not read (it is taken as the face)", ex); facts = null; }
                    var c = Proof3DCarve.Classify(facts);
                    if (c == null) { shapes[i].shadow = true; shapes[i].id = 0; continue; }
                    // leaf shine (2026-12-15): leaf on the shape or on its groups is metal. Classify reads the groups' tags
                    // too, so its answer stands (a group's paint over a leaf engraving type is paint); the shape's own
                    // reading (IsLeaf) only where its tags were not read
                    bool metal = facts != null ? c.Value.Metal : shapes[i].metal;
                    shapes[i].metal = metal;
                    shapes[i].id = ids.Of(c.Value.Cls, metal);
                }
                classes = ids.ForPage(Proof3DCarve.Depth);
                // a band wrapped round the tablet: the face borders it carries on across (docs\BandBuilder-Plan.md B5 step 9)
                ids.AddOpen(Proof3DCarve.BandRecords(kept.Select(k => (k.S, k.Chain)), said));
                open = ids.Open;
            }
            var parts = new List<string>();
            foreach (var kv in skipped.OrderBy(x => x.Key, StringComparer.Ordinal)) parts.Add(kv.Value + " " + kv.Key);
            if (partial) parts.Add("too detailed");
            why = parts.Count > 0 ? string.Join(", ", parts) : null;
            return FaceVectorPure.Payload(ow, oh, shapes, classes, skipped, partial, open, heat);
        }

        // ------------------------------------------------------------------ paths read, lettering, linked copies

        // the ways said in the log, once a CorelDRAW session each
        private static readonly HashSet<string> _told = new HashSet<string>(StringComparer.Ordinal);

        private static void TellOnce(string key, string line)
        {
            lock (_told) { if (!_told.Add(key)) return; }
            Log.Write(line);
        }

        private static string WayWords(string way)
        {
            switch (way)
            {
                case "curve": return "from its drawn curve";
                case "twin curve": return "from its linked copy's drawn curve on the stone's page";
                case "font": return "from its font (checked against CorelDRAW's box of it)";
                case "twin font": return "from its font (checked against CorelDRAW's box of its linked copy on the stone's page)";
                case "linked copy": return "from its linked copy on the stone's page";
                default: return way;
            }
        }

        // CorelDRAW's path points copied (null for none)
        private static FaceVectorPure.El[] Els(CurveElement[] info)
        {
            if (info == null || info.Length == 0) return null;
            var els = new FaceVectorPure.El[info.Length];
            for (int i = 0; i < info.Length; i++)
            {
                var e = info[i];
                els[i] = new FaceVectorPure.El(e.PositionX, e.PositionY, (byte)(int)e.ElementType, (e.Flags & (byte)cdrCurveElementFlags.cdrFlagClosed) != 0);
            }
            return els;
        }

        private static bool HasSize(IList<FaceVectorPure.El> els)
        {
            var b = FaceVectorPure.Box(els);
            return b != null && (b[2] - b[0] > 1e-9 || b[3] - b[1] > 1e-9);
        }

        // a shape's path where it is (its curve, else its drawn curve; never converted), or null
        private static List<FaceVectorPure.El> ReadCurve(Shape s, cdrShapeType t, Proof3DCarve.Said said)
        {
            try
            {
                CurveElement[] info;
                if (t == cdrShapeType.cdrCurveShape) info = s.Curve?.GetCurveInfo();
                else
                {
                    Curve dc = null;
                    try { dc = s.DisplayCurve; info = dc?.GetCurveInfo(); }
                    finally { Proof3DArt.Release(dc); }
                }
                var els = Els(info);
                return els?.ToList();
            }
            catch (Exception ex) { said.Once("a linked copy's outline was not read (" + t + ")", ex); return null; }
        }

        /// <summary>
        /// One text's letters in its face page's frame (drawing units), or null with the skipped kind (text, textfit, textpath,
        /// texteffect, textframe, textfont, textpage). Owner test 2026-12-09: a plain Artistic text gave no drawn curve
        /// (live text has none), and its face page was not in front. In order: the text where it can be measured (its face page
        /// in front: itself; else its linked copy on the stone's page in front, SbLinks), its drawn curve if CorelDRAW gives
        /// one; else the letters built from its font (FaceText) and accepted only when their box is CorelDRAW's box of it.
        /// Each read is under its own marker (vec-text, vec-twin, vec-text-data, vec-text-box). way: how it was read (log).
        /// The COM objects these reads make (its text, story, lines, ranges, frame, effects) are let go at once (crash review
        /// 2026-12-09: the automatic refresh made new ones each time).
        /// </summary>
        private static FaceVectorPure.El[] TextPath(Document d, Page page, Proof3DArt.FaceSeen face, Leaf leaf, ReadCtx ctx, bool faceFront,
            double ox, double oy, double ow, double oh, double k, FaceVectorPure.Budget budget, Proof3DCarve.Said said, out string kind, out bool tooBig, out string way)
        {
            kind = null; tooBig = false; way = null;
            var s = leaf.S;
            Proof3DSteps.Mark("vec-text", face.Key);
            try
            {
                // crash review 2026-12-09: a long text is never read (its curve is one call the time limit cannot stop)
                int chars = CharCount(s);
                if (chars > MaxTextChars) { tooBig = true; return null; }
                // where the text can be measured: itself with its face page in front, else its linked copy on the stone's page
                Shape src = null; double mdx = 0, mdy = 0; bool twin = false;
                if (faceFront) src = s;
                else
                {
                    var tw = ctx.TwinLeaf(face, page, leaf, said, budget);
                    if (tw.Shape != null) { src = tw.Shape; mdx = tw.Dx; mdy = tw.Dy; twin = true; }
                    else TellOnce("twin-none|" + face.Key, "3d vectors: the " + face.Label + " lettering has no linked copy to read on the page in front (" + (tw.Why ?? "none") + "; said once a session)");
                }
                // its drawn curve, if this CorelDRAW gives one (0.1.7 on 2026-12-09: none for a plain text, no error); the
                // copy's under vec-twin (crash review 2026-12-09)
                Proof3DSteps.Mark("vec-text", face.Key);
                var curve = twin ? InTwin(face.Key, () => ReadCurve(src, cdrShapeType.cdrTextShape, said)) : ReadCurve(src ?? s, cdrShapeType.cdrTextShape, said);
                // (a curve with a size is used from a page not in front too, as any other shape's: the 0 x 0 check covers it)
                double[] measured = null;
                bool curveOff = false;
                if (curve != null && HasSize(curve))
                {
                    // owner 2026-12-15 ("When I scale text up it is not showing on the monument face"): a drawn curve is checked
                    // against CorelDRAW's box of the text where it measures (a curve given before the text's scale, in another
                    // frame, is set onto the box; one of another shape is not used and the letters are built from the font)
                    if (src != null)
                    {
                        Proof3DSteps.Mark("vec-text-box", face.Key);
                        src.GetBoundingBox(out var cbx, out var cby, out var cbw, out var cbh, false);
                        measured = new[] { cbx, cby, cbw, cbh };
                        Proof3DSteps.Mark("vec-text", face.Key);
                    }
                    var onBox = FaceText.CurveOnBox(curve, measured, k, out var curveNote);
                    if (onBox != null)
                    {
                        if (curveNote != null) TellOnce("curve-box|" + face.Key, "3d vectors: a " + face.Label + " text: " + curveNote + " (said once a session)");
                        var moved = twin ? FaceText.Shift(onBox, mdx, mdy) : onBox;
                        if (!twin || FaceText.Inside(FaceText.Box(moved), k, ox, oy, ow, oh)) { way = twin ? "twin curve" : "curve"; return moved.ToArray(); }
                    }
                    else curveOff = true;
                }
                TellOnce("text-curve-empty", "3d vectors: a text's drawn curve was " + (curve == null ? "not given" : curveOff ? "not the shape of CorelDRAW's box of the text" : "empty or 0 x 0")
                    + " (its face page in front: " + (faceFront ? "yes" : "no") + "); its letters are built from its font (said once a session)");
                // what the letters from the font cannot follow
                Proof3DSteps.Mark("vec-text-data", face.Key);
                kind = TextRefusal(s, out var why);
                if (kind != null) { TellOnce("refuse|" + kind, "3d vectors: a " + face.Label + " text is shown flat: " + why + " (said once a session)"); return null; }
                if (src == null) { kind = "textpage"; return null; }
                if (twin)
                {
                    // the linked copy must not have an effect of its own either
                    kind = TextRefusal(src, out why);
                    if (kind != null) { TellOnce("refuse|" + kind, "3d vectors: a " + face.Label + " text's linked copy is shown flat: " + why + " (said once a session)"); return null; }
                }
                var lines = TextLines(src, k, out kind, out why, out var m);
                if (lines == null) { TellOnce("refuse|" + kind + "|" + why, "3d vectors: a " + face.Label + " text is shown flat: " + why + " (said once a session)"); return null; }
                if (measured == null)
                {
                    Proof3DSteps.Mark("vec-text-box", face.Key);
                    double bx, by, bw, bh;
                    src.GetBoundingBox(out bx, out by, out bw, out bh, false);
                    measured = new[] { bx, by, bw, bh };
                }
                Proof3DSteps.Mark("vec-text-data", face.Key);
                var built = Built(lines, m, measured, k, out why, out var note);
                if (built == null)
                {
                    // correctness review 2026-12-09: its own kind (the letters from its font did not match CorelDRAW's box,
                    // or characters are missing from the font), not "a text CorelDRAW gave no outline for"
                    kind = "textfit";
                    TellOnce("fit|" + face.Key, "3d vectors: a " + face.Label + " text's letters from its font were not used: " + why + " (said once a session)");
                    return null;
                }
                if (note != null) TellOnce("fitnote|" + note, "3d vectors: a text's letters from its font: " + note + " (said once a session)");
                if (twin)
                {
                    built = FaceText.Shift(built, mdx, mdy);
                    if (!FaceText.Inside(FaceText.Box(built), k, ox, oy, ow, oh))
                    {
                        kind = "textpage";
                        TellOnce("twin-off-text", "3d vectors: a " + face.Label + " text's linked copy does not land on its face when moved back; not used (said once a session)");
                        return null;
                    }
                }
                way = twin ? "twin font" : "font";
                return built.ToArray();
            }
            catch (Exception ex)
            {
                said.Once("a text was not read", ex);
                kind = kind ?? "text";
                return null;
            }
            finally { Proof3DSteps.Mark("vec-design", face.Key); }
        }

        // COM objects made by a read, let go now (never a shape: only the text objects, collections and ranges read here)
        private static void Rel(params object[] os) { foreach (var o in os) Proof3DArt.Release(o); }

        // a text's character count (-1 when not read)
        private static int CharCount(Shape s)
        {
            global::Corel.Interop.VGCore.Text tx = null; TextRange story = null; TextCharacters chars = null;
            try { tx = s.Text; story = tx.Story; chars = story.Characters; return chars.Count; }
            catch { return -1; }
            finally { Rel(chars, story, tx); }
        }

        /// <summary>Why a text's letters cannot be built from its font (the skipped kind), from cheap reads only, or null.</summary>
        private static string TextRefusal(Shape s, out string why)
        {
            why = null;
            global::Corel.Interop.VGCore.Text tx = null;
            try
            {
                tx = s.Text;
                var tt = tx.Type;
                if (tt == cdrTextType.cdrArtisticFittedText || tt == cdrTextType.cdrParagraphFittedText) { why = "it is fitted to a path"; return "textpath"; }
                TextFrame fr = null;
                try { fr = tx.Frame; if (fr != null && fr.IsFittedToPath) { why = "it is fitted to a path"; return "textpath"; } }
                catch { }
                finally { Rel(fr); }
                int fx = 0;
                Effects efs = null;
                try { efs = s.Effects; fx = efs.Count; } catch { fx = 0; }
                finally { Rel(efs); }
                if (fx > 0) { why = "it has an envelope, a perspective or another effect"; return "texteffect"; }
                if (tt == cdrTextType.cdrParagraphText) { why = "it is paragraph text (in a frame)"; return "textframe"; }
                try { if (tx.FramesInLink > 1) { why = "its frames are linked"; return "textframe"; } } catch { }
                return null;
            }
            finally { Rel(tx); }
        }

        /// <summary>Whether a text has a real bullet or drop cap (pure on the effect values; owner test 2026-12-09: "mixed" alone is
        /// not one). Each paragraph is asked only when the whole story says "mixed"; a paragraph that cannot be read counts as
        /// none.</summary>
        internal static bool IsBulletOrDropCap(int effect) => effect == (int)cdrTextEffect.cdrTextEffectBullet || effect == (int)cdrTextEffect.cdrTextEffectDropCap;

        private static bool HasBulletOrDropCap(TextRange story)
        {
            int whole;
            try { whole = (int)story.Effect; } catch { return false; }
            if (IsBulletOrDropCap(whole)) return true;
            if (whole != (int)cdrTextEffect.cdrTextEffectMixed) return false;
            global::Corel.Interop.VGCore.TextParagraphs paras = null;
            try
            {
                paras = story.Paragraphs;
                int n = 0;
                foreach (TextRange p in paras)
                {
                    try { if (IsBulletOrDropCap((int)p.Effect)) return true; }
                    catch { }
                    finally { Proof3DArt.Release(p); }
                    if (++n >= 200) break;
                }
            }
            catch { }
            finally { Proof3DArt.Release(paras); }
            return false;
        }

        /// <summary>
        /// A text's lines read for FaceText (read only: its story's lines, each line's runs of one font, size and style, the
        /// spacing and alignment, and its matrix). Null with the kind and why when something cannot be followed: a bullet or
        /// drop cap, justified lines, small capitals, raised, lowered, shifted or turned characters, or a font not in
        /// Windows' own font folders (owner rule: never another vendor's font files) or not found. Each line and range, the
        /// collections and the story are let go as they are done with (crash review 2026-12-09).
        /// </summary>
        private static List<FaceText.Line> TextLines(Shape s, double k, out string kind, out string why, out double[] m)
        {
            kind = null; why = null; m = null;
            if (!(k > 0)) k = 1;
            global::Corel.Interop.VGCore.Text tx = null;
            TextRange story = null;
            global::Corel.Interop.VGCore.TextLines all = null;
            try
            {
                tx = s.Text;
                story = tx.Story;
                // owner test 2026-12-09 22:20: CorelDRAW gives a plain Artistic text's whole story the "mixed" effect (-1), not
                // "none", so only a real bullet or drop cap refuses it; "mixed" is looked at paragraph by paragraph
                if (HasBulletOrDropCap(story)) { kind = "texteffect"; why = "it has a bullet or a drop cap"; return null; }
                var lines = new List<FaceText.Line>();
                all = story.Lines;
                foreach (TextRange ln in all)
                {
                    TextRanges ranges = null;
                    try
                    {
                        var line = new FaceText.Line();
                        var al = ln.Alignment;
                        if (al == cdrAlignment.cdrFullJustifyAlignment || al == cdrAlignment.cdrForceJustifyAlignment || al == cdrAlignment.cdrMixedAlignment) { kind = "texteffect"; why = "its lines are justified"; return null; }
                        line.Align = al == cdrAlignment.cdrCenterAlignment ? 1 : al == cdrAlignment.cdrRightAlignment ? 2 : 0;
                        double spacing = ln.LineSpacing;
                        var st = ln.LineSpacingType;
                        double maxEm = 0, charH = 0;
                        ranges = ln.EnumRanges(cdrTextPropertySet.cdrTextPropertyFont | cdrTextPropertySet.cdrTextPropertySize | cdrTextPropertySet.cdrTextPropertyStyle);
                        foreach (TextRange r in ranges)
                        {
                            try
                            {
                                var words = r.Text ?? "";
                                if (words.Length == 0) continue;
                                var cs = r.Case;
                                if (cs == cdrFontCase.cdrSmallCapsFontCase || cs == cdrFontCase.cdrMixedFontCase) { kind = "texteffect"; why = "it has small capitals"; return null; }
                                if (cs == cdrFontCase.cdrAllCapsFontCase) words = words.ToUpperInvariant();
                                if (r.Position != cdrFontPosition.cdrNormalFontPosition) { kind = "texteffect"; why = "it has raised or lowered characters"; return null; }
                                if (Math.Abs(r.CharAngle) > 1e-3 || r.HorizShift != 0 || r.VertShift != 0) { kind = "texteffect"; why = "it has turned or shifted characters"; return null; }
                                string font = r.Font;
                                bool bold = r.Bold, italic = r.Italic;
                                var gf = FontFace(font, bold, italic, out why);
                                if (gf == null) { kind = "textfont"; return null; }
                                double em = r.Size / 72.0 / k;
                                if (!(em > 0)) { kind = "text"; why = "its size was not read"; return null; }
                                double space = gf.Space * em;
                                line.Runs.Add(new FaceText.Run
                                {
                                    Text = words, GlyphOf = gf.GlyphOf, Size = em,
                                    CharExtra = r.CharSpacing / 100.0 * space, WordExtra = (r.WordSpacing - 100) / 100.0 * space
                                });
                                maxEm = Math.Max(maxEm, em);
                                double h = gf.Height > 0 ? gf.Height : 1.2;
                                charH = Math.Max(charH, h * em);
                            }
                            finally { Rel(r); }
                        }
                        if (st == cdrLineSpacingType.cdrPointLineSpacing) line.Pitch = spacing / 72.0 / k;
                        else if (st == cdrLineSpacingType.cdrPercentOfPointSizeLineSpacing) line.Pitch = spacing / 100.0 * maxEm;
                        else line.Pitch = spacing / 100.0 * charH;
                        lines.Add(line);
                    }
                    finally { Rel(ranges, ln); }
                }
                if (lines.Count == 0 || lines.All(l => l.Runs.Count == 0)) { kind = "text"; why = "it has no letters"; return null; }
                double d11, d12, d21, d22, mx, my;
                s.GetMatrix(out d11, out d12, out d21, out d22, out mx, out my);
                m = new[] { d11, d12, d21, d22, mx, my };
                return lines;
            }
            finally { Rel(all, story, tx); }
        }

        /// <summary>
        /// A font's letters for the 3D view. First from its font file, only in Windows' own font folders (owner rule: never
        /// another vendor's font file is opened; correctness review 2026-12-09: the listed files are filtered before any is
        /// opened, LetteringFonts.WindowsFace). Owner, 2026-12-09 ("MLC Broad Double Outline CR Outlined" went flat):
        /// CorelDRAW gives a name cut to 31 characters, matched now to the installed names that start with it and to the font
        /// files' own names; as the last way, for a font installed in Windows only, its outlines are asked of Windows by name
        /// (GdiGlyphs: no file opened by DeepCarve). One log line per font and style per session says which way, or why not.
        /// </summary>
        private static FaceText.Font FontFace(string font, bool bold, bool italic, out string why)
        {
            why = null;
            if (string.IsNullOrWhiteSpace(font)) { why = "its font has no name"; return null; }
            var key = font.Trim() + "|" + bold + "|" + italic;
            // review 2026-12-09: a font that could not be used is tried again after FontRetryMs (one installed while CorelDRAW
            // is open, or whose names were still being read); a font found is kept for the session
            lock (FontsSeen)
            {
                if (FontsSeen.TryGetValue(key, out var seen) && (seen.Font != null || Proof3DSteps.Since(seen.Tick) < FontRetryMs)) { why = seen.Why; return seen.Font; }
            }
            FaceText.Font found = null;
            string how;
            var gf = LetteringFonts.WindowsFace(font, bold, italic, out var elsewhere, out var file);
            string path = null;
            try { path = gf?.FontUri.LocalPath; } catch { }
            if (gf != null && (path == null || LetteringFonts.InWindowsFonts(path)))
            {
                found = FaceText.OfFace(gf);
                how = "-> " + System.IO.Path.GetFileName(file ?? path ?? "?") + (LetteringFonts.MaybeCut(font) ? " (a name Windows cut to 31 characters)" : "");
            }
            else
            {
                string tried = elsewhere ? "its file is only outside Windows' own font folders" : "no font file in Windows' own font folders has this name"
                    + (LetteringFonts.MaybeCut(font) ? " or starts with it" : "");
                // the last way: Windows' own outlines by the font's name. Owner, 2026-12-10: "Make all computer installed fonts
                // work in the 3D view": every font Windows itself gives under this name is used (one registered from another
                // folder, a collection, a font CorelDRAW turned on for itself: this code runs inside CorelDRAW). DeepCarve opens
                // no font file here; Windows gives the outlines, and only when the font it gives is the one asked (SameFont).
                {
                    try
                    {
                        found = GdiGlyphs.Font(font, bold, italic, out var info);
                        if (found != null && !LetteringFonts.SameFont(font, info?.Family, info?.Face, info?.Full))
                        {
                            tried += "; Windows gave " + (info?.Full ?? info?.Family ?? "another font") + " for it";
                            found = null;
                        }
                    }
                    catch (Exception ex) { tried += "; Windows did not give its outlines (" + ex.Message + ")"; found = null; }
                    if (found == null && !tried.Contains("Windows ")) tried += "; Windows has no outline font of this name";
                }
                how = found != null ? "-> its outlines from Windows by name (" + tried + ")" : "not used: " + tried;
                if (found == null) why = "its font (" + font + ") could not be matched to a font installed on this computer";
            }
            if (found != null) found.GlyphOf = FaceText.WithSpares(found.GlyphOf, () => SpareFont(bold, italic)?.GlyphOf);
            Log.Write("3d vectors: font \"" + font + "\"" + (bold ? " bold" : "") + (italic ? " italic" : "") + " " + how);
            int now = Environment.TickCount;
            lock (FontsSeen) { FontsSeen[key] = (found, why, now == 0 ? 1 : now); }
            return found;
        }

        // a character the text's font does not have (CorelDRAW then draws it from another font): Arial's, then Segoe UI
        // Symbol's, both Windows' own. The box check (Built) still decides whether the letters are the text.
        private static FaceText.Font SpareFont(bool bold, bool italic)
        {
            lock (FontsSeen)
            {
                var key = "\u0001spare|" + bold + "|" + italic;
                if (FontsSeen.TryGetValue(key, out var seen)) return seen.Font;
                FaceText.Font f = null;
                try
                {
                    var a = FaceText.OfFace(LetteringFonts.WindowsFace("Arial", bold, italic, out _));
                    var b = FaceText.OfFace(LetteringFonts.WindowsFace("Segoe UI Symbol", false, false, out _));
                    if (a != null && b != null) { var ga = a.GlyphOf; var gb = b.GlyphOf; a.GlyphOf = ch => ga(ch) ?? gb(ch); }
                    f = a ?? b;
                }
                catch { f = null; }
                FontsSeen[key] = (f, null, 1);
                return f;
            }
        }

        /// <summary>How long a font that could not be used is not looked up again (ms).</summary>
        internal const int FontRetryMs = 60000;

        // the fonts looked up this session (one log line each; a font not used again after FontRetryMs)
        private static readonly Dictionary<string, (FaceText.Font Font, string Why, int Tick)> FontsSeen = new Dictionary<string, (FaceText.Font, string, int)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The letters laid out and put through the text's matrix (or the matrix without its scale), moved onto CorelDRAW's
        /// box of the text (FaceText.Fit; a text of several lines may have its line pitch fitted when nothing else differs).
        /// Null with why when no way matches. note: what was fitted (for the log).
        /// </summary>
        internal static List<FaceVectorPure.El> Built(List<FaceText.Line> lines, double[] m, double[] measured, double k, out string why, out string note)
        {
            why = null; note = null;
            var local = FaceText.Layout(lines, 1, out int missing);
            if (missing > 0) { why = missing + " character(s) are not in the font"; return null; }
            if (local.Count == 0) { why = "the letters gave no outline"; return null; }
            foreach (var mm in FaceText.Variants(m))
            {
                var pts = FaceText.Transform(local, mm);
                var r = FaceText.Fit(FaceText.Box(pts), measured, k, out var dx, out var dy);
                if (r == null)
                {
                    if (mm != m) note = "the matrix was used without its scale";
                    if (Math.Abs(dx) * k > 0.01 || Math.Abs(dy) * k > 0.01) note = (note == null ? "" : note + "; ") + "moved onto CorelDRAW's box";
                    return FaceText.Shift(pts, dx, dy);
                }
                why = why ?? r;
                if (lines.Count > 1 && FaceText.Upright(mm))
                {
                    var lb = FaceText.Box(local);
                    double sum = lines.Skip(1).Sum(l => l.Pitch);
                    var f = lb == null ? null : FaceText.PitchScale(lb[3] - lb[1], sum, measured[3] / mm[3]);
                    if (f != null)
                    {
                        var again = FaceText.Transform(FaceText.Layout(lines, f.Value, out _), mm);
                        if (FaceText.Fit(FaceText.Box(again), measured, k, out dx, out dy) == null)
                        {
                            note = "the line pitch was fitted (x " + Math.Round(f.Value, 3) + ")";
                            return FaceText.Shift(again, dx, dy);
                        }
                    }
                }
            }
            // owner, 2026-12-10 (every installed font shows): letters that are near CorelDRAW's box but not within the check
            // (kerning, ligatures, a font's own spacing rules) are set onto that box rather than the text shown flat.
            // Owner 2026-12-15 ("When I scale text up it is not showing on the monument face"): a text made bigger by its
            // corner handles or its font size may keep that scale where it is not read here (more than a third bigger was
            // refused, and the text vanished): letters of the text's shape are scaled evenly onto CorelDRAW's box
            // (FaceText.Place), whatever their size
            foreach (var mm in FaceText.Variants(m))
            {
                var on = FaceText.Place(FaceText.Transform(local, mm), measured, k, out var placedNote);
                if (on != null)
                {
                    note = placedNote ?? "set onto CorelDRAW's box";
                    why = null;
                    return on;
                }
            }
            return null;
        }

        /// <summary>
        /// The linked copies of one Faces call (SbLinks): for a face page not in front, its design's copy on the stone's page
        /// when that page is in front (it measures there) and the link is in step. Crash review 2026-12-09: nothing on a page
        /// not in front is ever measured here: the stone's page must be the page in front BEFORE the links are read (their
        /// partners are measured), the stone side's sync fingerprint is checked (it measures, on the page in front), and the
        /// face side only by keys that need no size (type, words, a group's makeup) against the stone's copies. The links and
        /// the stone's designs are read once per stone per call. Read only, under the vec-twin marker (the caller's marker is
        /// put back after).
        /// </summary>
        private sealed class ReadCtx
        {
            private readonly Document _d;
            private readonly Dictionary<string, TwinFace> _faces = new Dictionary<string, TwinFace>(StringComparer.Ordinal);
            private readonly Dictionary<string, StoneLinks> _stones = new Dictionary<string, StoneLinks>(StringComparer.Ordinal);
            public ReadCtx(Document d) { _d = d; }

            internal struct Twin { public Shape Shape; public double Dx, Dy; public string Why; }

            private sealed class TwinFace
            {
                public string Why;
                public double Dx, Dy;
                public readonly Dictionary<int, Shape> ByTop = new Dictionary<int, Shape>();
            }

            // one stone's links and its designs on its page (read once per call; Why when its page is not in front)
            private sealed class StoneLinks
            {
                public string Why;
                public List<SbLinks.Link> Links;
                public Dictionary<SbLinks.Link, List<Shape>> Mains;
            }

            // a shape's key without a size (read on a page not in front too: no measuring): type, a text's words, a group's
            // keys of its shapes (two levels)
            private static string Sig(Shape s, int depth = 0)
            {
                try
                {
                    var t = s.Type;
                    if (t == cdrShapeType.cdrTextShape)
                    {
                        global::Corel.Interop.VGCore.Text tx = null; TextRange st = null;
                        try { tx = s.Text; st = tx.Story; return "t|" + st.Text; }
                        finally { Proof3DArt.Release(st); Proof3DArt.Release(tx); }
                    }
                    if (t == cdrShapeType.cdrGroupShape)
                    {
                        global::Corel.Interop.VGCore.Shapes kids = null;
                        try
                        {
                            kids = s.Shapes;
                            int n = kids.Count;
                            if (depth >= 2 || n > 50) return "g|" + n;
                            var parts = new List<string>();
                            foreach (Shape c in kids) parts.Add(Sig(c, depth + 1) ?? "?");
                            return "g|" + n + "[" + string.Join(";", parts) + "]";
                        }
                        finally { Proof3DArt.Release(kids); }
                    }
                    return ((int)t).ToString(CultureInfo.InvariantCulture);
                }
                catch { return null; }
            }

            // a shape's pair mark (the "p" its link tag shares with its copy; SbLinks.CopyOver), or null
            private static string PairMark(Shape s)
            {
                try
                {
                    var t = ToolKit.GetTag(s, SbLinks.TwinTag);
                    if (string.IsNullOrEmpty(t) || !t.TrimStart().StartsWith("{")) return null;
                    return (string)JObject.Parse(t)["p"];
                }
                catch { return null; }
            }

            private StoneLinks StoneOf(string stone)
            {
                stone = stone ?? "";
                if (_stones.TryGetValue(stone, out var known)) return known;
                var sl = new StoneLinks();
                _stones[stone] = sl;
                try
                {
                    // the stone's page must be the page in front before anything of it is read (the links measure the
                    // partners on it): a face page in front, or another page, and nothing is read
                    Page active = null;
                    try { active = _d.ActivePage; } catch { }
                    if (active == null || SbLinks.Mark(active) != null) { sl.Why = "the stone's page is not in front"; return sl; }
                    var mp = SbLinks.MainPage(_d, stone);
                    if (mp == null || Idx(mp) != Idx(active)) { sl.Why = "the stone's page is not in front"; return sl; }
                    sl.Links = SbLinks.Links(_d, stone);
                    sl.Mains = SbLinks.MainDesigns(sl.Links);
                }
                catch (Exception ex) { sl.Why = "the links were not read (" + ex.GetType().Name + ")"; sl.Links = null; sl.Mains = null; }
                return sl;
            }

            private TwinFace FaceOf(Proof3DArt.FaceSeen face, Page page)
            {
                var key = face.Stone + "|" + face.Key;
                if (_faces.TryGetValue(key, out var known)) return known;
                var tf = new TwinFace();
                _faces[key] = tf;
                try
                {
                    var sl = StoneOf(face.Stone);
                    if (sl.Why != null) { tf.Why = sl.Why; return tf; }
                    int pi = Idx(page);
                    var l = sl.Links.FirstOrDefault(x => x.Key == face.Key && x.Partner != null && Idx(x.FacePage) == pi);
                    if (l == null) { tf.Why = "the face is not linked to the stone"; return tf; }
                    if (!InFront(_d, l.MainPage)) { tf.Why = "the stone's page is not in front"; return tf; }
                    var main = sl.Mains.TryGetValue(l, out var ms) ? ms : new List<Shape>();
                    // the stone side is checked by its fingerprint (measured on the page in front); the face side, on a page
                    // not in front, never is (that measures there): its shapes' keys must be the stone's copies' keys
                    var sync = l.Mark?["sync"] as JObject;
                    if (sync == null || (string)sync["m"] != SbLinks.Hash(main, l.MOX, l.MOY))
                    { tf.Why = "the link to the stone is not up to date"; return tf; }
                    var top = SbLinks.FaceDesign(l);
                    var myKey = top.Select(x => Sig(x)).ToList();
                    var theirKey = main.Select(x => Sig(x)).ToList();
                    if (!FaceText.SameKeys(myKey, theirKey)) { tf.Why = "the face page and the stone hold different designs (the link is not up to date)"; return tf; }
                    var at = FaceText.PairTwins(top.Select(PairMark).ToList(), myKey, main.Select(PairMark).ToList(), theirKey);
                    for (int i = 0; i < top.Count; i++)
                    {
                        if (at[i] < 0) continue;
                        try { tf.ByTop[top[i].StaticID] = main[at[i]]; } catch { }
                    }
                    tf.Dx = l.FX - l.MX; tf.Dy = l.FY - l.MY;
                    if (tf.ByTop.Count == 0) tf.Why = "no copy on the stone matches for sure";
                    else if (tf.ByTop.Count < top.Count)
                        TellOnce("twin-some|" + key, "3d vectors: " + (top.Count - tf.ByTop.Count) + " of the " + face.Label + " design's " + top.Count
                            + " shapes have no copy on the stone that is surely theirs (alike shapes); they are not read from a copy (said once a session)");
                }
                catch (Exception ex) { tf.Why = "the links were not read (" + ex.GetType().Name + ")"; tf.ByTop.Clear(); }
                return tf;
            }

            private static int Idx(Page p) { try { return p.Index; } catch { return -2; } }

            /// <summary>The linked copy of one leaf of a face design (its top shape's copy, then the same child at each group
            /// level), with the move back onto the face page; Shape null with Why when there is none to trust. Runs under the
            /// vec-twin marker (crash review 2026-12-09) and puts the caller's back; nothing is read once the call's time is
            /// out.</summary>
            public Twin TwinLeaf(Proof3DArt.FaceSeen face, Page page, Leaf leaf, Proof3DCarve.Said said, FaceVectorPure.Budget budget)
            {
                if (budget != null && budget.CallOut && !_faces.ContainsKey(face.Stone + "|" + face.Key)) return new Twin { Why = "the live view's time was used up" };
                return InTwin(face.Key, () =>
                {
                    var tf = FaceOf(face, page);
                    if (tf.Why != null && tf.ByTop.Count == 0) return new Twin { Why = tf.Why };
                    try
                    {
                        var top = leaf.Chain.Count > 0 ? leaf.Chain[0] : leaf.S;
                        if (!tf.ByTop.TryGetValue(top.StaticID, out var cur)) return new Twin { Why = "its copy was not matched for sure" };
                        for (int i = 0; i < leaf.Chain.Count; i++)
                        {
                            var parent = leaf.Chain[i];
                            var child = i + 1 < leaf.Chain.Count ? leaf.Chain[i + 1] : leaf.S;
                            int at = 0, n = 0, want = child.StaticID, pn = 0, cn = -1;
                            global::Corel.Interop.VGCore.Shapes ps = null, cs = null;
                            try
                            {
                                ps = parent.Shapes;
                                pn = ps.Count;
                                foreach (Shape c in ps) { n++; if (c.StaticID == want) { at = n; break; } }
                                if (at == 0 || cur.Type != cdrShapeType.cdrGroupShape) return new Twin { Why = "its group's copy differs" };
                                cs = cur.Shapes;
                                cn = cs.Count;
                                if (cn != pn) return new Twin { Why = "its group's copy differs" };
                                cur = cs[at];
                            }
                            finally { Proof3DArt.Release(cs); Proof3DArt.Release(ps); }
                        }
                        if (cur.Type != leaf.S.Type) return new Twin { Why = "its copy is another kind of shape" };
                        if (leaf.Text && Sig(cur) != Sig(leaf.S)) return new Twin { Why = "its copy's words differ" };
                        return new Twin { Shape = cur, Dx = tf.Dx, Dy = tf.Dy };
                    }
                    catch (Exception ex) { said.Once("a linked copy was not matched", ex); return new Twin { Why = "not matched (" + ex.GetType().Name + ")" }; }
                });
            }
        }

        /// <summary>Runs a read of a linked copy (on the stone's page) under the vec-twin marker, and puts the caller's marker
        /// back after it (crash review 2026-12-09: a crash there is logged as vec-twin, not as the step round it).</summary>
        private static T InTwin<T>(string faceKey, Func<T> work)
        {
            var step = Proof3DSteps.LastStep;
            var at = Proof3DSteps.LastFace;
            Proof3DSteps.Mark("vec-twin", faceKey);
            try { return work(); }
            finally { Proof3DSteps.Mark(string.IsNullOrEmpty(step) ? "vec-design" : step, step == null ? faceKey : at); }
        }

        /// <summary>The design's top shapes from the back: the page's layers from the bottom up (a layer that does not print
        /// left out), each layer's shapes from the back (Shapes[1] is the front). A shape the walk missed goes last.</summary>
        private static List<Shape> BackToFront(Page page, List<Shape> design)
        {
            var ids = new Dictionary<int, Shape>();
            var rest = new List<Shape>();
            foreach (var s in design)
            {
                try { ids[s.StaticID] = s; } catch { rest.Add(s); }
            }
            var list = new List<Shape>();
            var seen = new HashSet<int>();
            try
            {
                foreach (var l in ArrangeShapes.LayersBottomUp(page))
                {
                    bool prints = true;
                    try { prints = l.Printable; } catch { }
                    foreach (var s in ArrangeShapes.BackToFront(l))
                    {
                        int id;
                        try { id = s.StaticID; } catch { continue; }
                        if (!ids.ContainsKey(id) || !seen.Add(id)) continue;
                        if (prints) list.Add(ids[id]);
                    }
                }
            }
            catch (Exception ex) { Log.Write("3d vectors: the face page's layers were not read in order (" + ex.GetType().Name + "); the design is read as listed"); list.Clear(); seen.Clear(); }
            foreach (var kv in ids) if (!seen.Contains(kv.Key)) list.Add(kv.Value);
            list.AddRange(rest);
            return list;
        }

        /// <summary>
        /// The leaves of one shape, back to front: a group's shapes from the back; an effect's own group (a shadow, contour,
        /// blend ...) and a PowerClip are not read (counted in skipped). Reads only (never Separate, Clear or any change).
        /// </summary>
        private static void Walk(Shape s, List<Shape> chain, List<Leaf> into, Action<string> skip, int depth, int cap)
        {
            if (depth > 40 || into.Count >= cap) return;
            cdrShapeType type = cdrShapeType.cdrNoShape;
            try { type = s.Type; } catch { }
            if (Proof3DCarve.IsEffectGroup(type)) { skip("effect"); return; }
            if (type == cdrShapeType.cdrGroupShape)
            {
                var kids = new List<Shape>();
                try { foreach (Shape k in s.Shapes) { kids.Add(k); if (kids.Count >= cap) break; } } catch { }
                kids.Reverse();
                var inner = new List<Shape>(chain) { s };
                foreach (var k in kids) { if (into.Count >= cap) break; Walk(k, inner, into, skip, depth + 1, cap); }
                return;
            }
            PowerClip clip = null;
            try { clip = s.PowerClip; } catch { }
            if (clip != null) { skip("powerclip"); return; }
            into.Add(new Leaf { S = s, Chain = chain, Text = type == cdrShapeType.cdrTextShape });
        }

        /// <summary>A colour as #rrggbb, read only (a colour of another model is converted on a COPY, never the shape's own).</summary>
        private static string Hex(Color c)
        {
            if (c == null) return null;
            int t = (int)c.Type;
            string h = null;
            if (t == 5) h = FaceVectorPure.Hex(5, c.RGBRed, c.RGBGreen, c.RGBBlue, 0, 0, 0, 0, 0);
            else if (t == 2) h = FaceVectorPure.Hex(2, 0, 0, 0, c.CMYKCyan, c.CMYKMagenta, c.CMYKYellow, c.CMYKBlack, 0);
            else if (t == 9) h = FaceVectorPure.Hex(9, 0, 0, 0, 0, 0, 0, 0, c.Gray);
            if (h != null) return h;
            Color copy = null;
            try
            {
                copy = c.GetCopy();
                copy.ConvertToRGB();
                return FaceVectorPure.Hex(5, copy.RGBRed, copy.RGBGreen, copy.RGBBlue, 0, 0, 0, 0, 0);
            }
            finally { Proof3DArt.Release(copy); }   // the copy made here (never the shape's own colour)
        }

        /// <summary>A fountain fill's stops: its start (0) and end (100) colours and every colour between (each read on its
        /// own; one not read is left out; a stop met twice is kept once, FaceVectorPure.GradOf).</summary>
        private static List<(string Hex, double Pos)> FountainStops(FountainFill fo, Proof3DCarve.Said said)
        {
            var stops = new List<(string Hex, double Pos)>();
            try { var h = Hex(fo.StartColor); if (h != null) stops.Add((h, 0)); } catch (Exception ex) { said.Once("a fountain fill's start colour was not read", ex); }
            try
            {
                foreach (FountainColor fc in fo.Colors)
                {
                    try { var h = Hex(fc.Color); if (h != null) stops.Add((h, fc.Position)); }
                    catch (Exception ex) { said.Once("a fountain fill's colour was not read", ex); }
                }
            }
            catch (Exception ex) { said.Once("a fountain fill's colours were not read", ex); }
            try { var h = Hex(fo.EndColor); if (h != null) stops.Add((h, 100)); } catch (Exception ex) { said.Once("a fountain fill's end colour was not read", ex); }
            return stops;
        }

        /// <summary>Metal leaf on the shape itself (leaf shine, 2026-12-15): its paint tag names leaf, its engraving type is a
        /// leaf type, or its fill is a leaf gradient (put on by hand from the palette). The cut classes add the groups' tags
        /// (Proof3DCarve.Classify).</summary>
        private static bool IsLeaf(Shape s)
        {
            // as Proof3DCarve.Classify: a leaf gradient, or the paint tag; the engraving type only when there is no paint tag
            // (paint over a leaf engraving type is paint)
            try { if (FillsPaints.ExactColor(s)?.IsLeaf == true) return true; } catch { }
            string paint = null;
            try { paint = EngravingTypes.PaintOf(s)?.Type; } catch { }
            if (paint != null) return FaceVectorPure.IsLeafName(paint);
            try { return FaceVectorPure.IsLeafName(EngravingTypes.Current((EngravingTypes.Of(s) ?? "").Trim())); } catch { return false; }
        }

        /// <summary>A shape's fill, transparency and outline into <paramref name="vs"/>. A library granite's texture is named
        /// (granite: its picture's address, the page draws it); any other texture, pattern or PostScript fill is not read.</summary>
        private static void Paint(Shape s, FaceVectorPure.VShape vs, double k, Dictionary<string, JToken> granites, Proof3DCarve.Said said, Action<string> skip)
        {
            try
            {
                var fill = s.Fill;
                var ft = fill.Type;
                switch (ft)
                {
                    case cdrFillType.cdrNoFill: vs.fill = null; break;
                    case cdrFillType.cdrUniformFill: vs.fill = Hex(fill.UniformColor); break;
                    case cdrFillType.cdrFountainFill:
                        {
                            // leaf shine (owner 2026-12-15): every stop and the angle, so the page draws the gradient (a
                            // linear one; any other kind is shown in its stops' average, no longer only the two ends')
                            var fo = fill.Fountain;
                            var stops = FountainStops(fo, said);
                            vs.fill = FaceVectorPure.MixStops(stops) ?? FaceVectorPure.Mix(Hex(fo.StartColor), Hex(fo.EndColor));
                            try { if (fo.Type == cdrFountainFillType.cdrLinearFountainFill) vs.grad = FaceVectorPure.GradOf(fo.Angle, stops); }
                            catch (Exception ex) { said.Once("a fountain fill's angle was not read", ex); }
                            break;
                        }
                    default:
                        {
                            GraniteTag tag = null;
                            try { tag = FillsGranite.ReadTag(s); } catch { }
                            if (tag != null && !string.IsNullOrWhiteSpace(tag.Key))
                            {
                                var finish = tag.FinishValue ?? GraniteFinish.Polish;
                                var gk = tag.Key + "|" + finish;
                                if (!granites.TryGetValue(gk, out var pic)) { pic = SbGranites.PictureFor(tag.Key, finish); granites[gk] = pic; }
                                var g = new JObject { ["key"] = tag.Key, ["finish"] = finish.ToString() };
                                if (pic is JObject po) { g["url"] = po["url"]; g["tileIn"] = po["tileIn"]; g["tileH"] = po["tileH"]; }
                                vs.granite = g;
                                try { vs.fill = FinishShades.HexOf(FillsFinish.K(finish)); } catch { vs.fill = null; }
                            }
                            else
                            {
                                // correctness review 2026-12-09: a finish swatch (frost, steeled, stippled ...: a picture fill
                                // with the DeepCarveFinish tag) is shown in its swatch's colour and carved as "surface", not flat
                                string fin = null;
                                try { fin = FillsFinishes.Of(s); } catch { fin = null; }
                                if (!string.IsNullOrWhiteSpace(fin))
                                {
                                    var sw = FillsFinishes.Find(fin);
                                    vs.fill = sw?.Rgb != null && sw.Rgb.Length == 3 ? FaceVectorPure.Hex(5, sw.Rgb[0], sw.Rgb[1], sw.Rgb[2], 0, 0, 0, 0, 0) : "#c0c0c0";
                                }
                                else { skip("texture"); vs.fill = null; }
                            }
                            break;
                        }
                }
            }
            catch (Exception ex) { said.Once("a shape's fill was not read", ex); vs.fill = null; }
            vs.metal = IsLeaf(s);
            try
            {
                var tr = s.Transparency;
                var tt = tr.Type;
                if (tt == cdrTransparencyType.cdrUniformTransparency) vs.a = Math.Max(0, Math.Min(1, 1 - tr.Uniform / 100.0));
                else if (tt == cdrTransparencyType.cdrFountainTransparency) vs.a = Math.Max(0, Math.Min(1, 1 - (tr.Start + tr.End) / 200.0));
            }
            catch { vs.a = 1; }
            try
            {
                var o = s.Outline;
                if (o.Type != cdrOutlineType.cdrNoOutline)
                {
                    double w = o.Width;
                    if (w > 0) vs.line = FaceVectorPure.LineOf(Hex(o.Color), w * k, o.BehindFill);
                }
            }
            catch (Exception ex) { said.Once("a shape's outline pen was not read", ex); }
        }
    }
}
