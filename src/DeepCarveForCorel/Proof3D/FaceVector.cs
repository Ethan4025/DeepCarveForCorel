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
    /// fills) is counted in "skipped": the page shows that face flat with a note and a "Make picture the old way" button
    /// (faceArtPicture: Proof3DArt.Export for that one face, only on a click).
    /// Each kind of CorelDRAW call runs under a crash marker (Proof3DSteps, method vec-auto or vec-user): vec-box, vec-design,
    /// vec-text (before the first text's DisplayCurve of a face), vec-classes, vec-done. A crash in one turns the vector
    /// reading off on this PC (Proof3DSteps.SafeVector) with a note.
    /// The pure part is <see cref="FaceVectorPure"/> (FaceVectorSelfTest).
    /// </summary>
    internal static class FaceVector
    {
        // said once a CorelDRAW session: the things still to be seen on a real drawing (design 2026-12-09)
        private static bool _toldText, _toldBack, _toldFront;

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
                    var vec = ReadFace(d, page, face, ox, oy, ow, oh, k, carve, budget, granites, out var why);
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
            FaceVectorPure.Budget budget, Dictionary<string, JToken> granites, out string why)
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
            var shapes = new List<FaceVectorPure.VShape>();
            var kept = new List<Leaf>();
            bool partial = leaves.Count >= cap, anySize = false;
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
                CurveElement[] info = null;
                bool tooBig = false;
                try
                {
                    if (t == cdrShapeType.cdrCurveShape) info = s.Curve?.GetCurveInfo();
                    else
                    {
                        // design 2026-12-09: the riskiest call not tried yet on a real drawing is a text's drawn curve: its own
                        // marker before each text (crash review: every text, so a crash on a later one is named too)
                        if (text)
                        {
                            Proof3DSteps.Mark("vec-text", face.Key);
                            // crash review 2026-12-09: a long text is never turned into its curve (that call cannot be cut
                            // short by the time limit): over MaxTextChars it is "too detailed"
                            int chars = -1;
                            try { chars = s.Text.Story.Characters.Count; } catch { chars = -1; }
                            if (chars > MaxTextChars) tooBig = true;
                        }
                        if (!tooBig)
                        {
                            Curve dc = null;
                            try { dc = s.DisplayCurve; info = dc?.GetCurveInfo(); }
                            finally { Proof3DArt.Release(dc); }   // a new curve made by this call (never the shape's own)
                        }
                        if (text) Proof3DSteps.Mark("vec-design", face.Key);
                    }
                }
                catch (Exception ex) { said.Once("a " + (text ? "text" : "shape") + "'s outline was not read (" + t + ")", ex); info = null; }
                if (tooBig) { partial = true; continue; }
                if (info == null || info.Length == 0) { Skip(text ? "text" : "shape"); continue; }
                if (!budget.Spend(info.Length)) { partial = true; break; }
                var els = new FaceVectorPure.El[info.Length];
                for (int i = 0; i < info.Length; i++)
                {
                    var e = info[i];
                    els[i] = new FaceVectorPure.El(e.PositionX, e.PositionY, (byte)(int)e.ElementType, (e.Flags & (byte)cdrCurveElementFlags.cdrFlagClosed) != 0);
                }
                var pb = FaceVectorPure.Box(els);
                if (pb != null && (pb[2] - pb[0] > 1e-9 || pb[3] - pb[1] > 1e-9)) anySize = true;
                if (text && !_toldText)
                {
                    _toldText = true;
                    Log.Write("3d vectors: a text's drawn curve gave " + info.Length + " points, " + (pb == null ? "no box" : Math.Round((pb[2] - pb[0]) * k, 3) + " x " + Math.Round((pb[3] - pb[1]) * k, 3) + " in")
                        + " (page in front: " + (InFront(d, page) ? "yes" : "no") + "; said once a session)");
                }
                var vs = new FaceVectorPure.VShape { d = FaceVectorPure.PathData(els, ox, oy, k) };
                // correctness review 2026-12-09: a font's letters fill by the nonzero rule (overlapping strokes of script
                // fonts are not holes)
                if (text) vs.rule = "nonzero";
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
                    shapes[i].id = ids.Of(c.Value.Cls, c.Value.Metal);
                }
                classes = ids.ForPage(Proof3DCarve.Depth);
            }
            var parts = new List<string>();
            foreach (var kv in skipped.OrderBy(x => x.Key, StringComparer.Ordinal)) parts.Add(kv.Value + " " + kv.Key);
            if (partial) parts.Add("too detailed");
            why = parts.Count > 0 ? string.Join(", ", parts) : null;
            return FaceVectorPure.Payload(ow, oh, shapes, classes, skipped, partial);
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
                        vs.fill = FaceVectorPure.Mix(Hex(fill.Fountain.StartColor), Hex(fill.Fountain.EndColor)); break;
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
