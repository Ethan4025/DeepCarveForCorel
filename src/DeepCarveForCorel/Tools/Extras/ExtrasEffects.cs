using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "Remove bevels" (Effects menu): takes the bevels off the selection, or the page when nothing is selected, as one
    /// undo step (no undo step when there is nothing to take off). And the flattening Make cuttable does first
    /// (<see cref="FlattenForCut"/>): what the "Remove effects" tool did until toolbar round 2 (2026-12-06), when it was
    /// replaced by Hide / Show effects (<see cref="EffectsToggle"/>), which only hides effects and puts them back.
    /// </summary>
    internal static class ExtrasEffects
    {
        // ------------------------------------------------------------------ where

        /// <summary>The selection, or every shape on the page's usable layers when nothing is selected.</summary>
        private static List<Shape> Scope(Document d, out bool page)
        {
            var list = new List<Shape>();
            ShapeRange sel = null;
            try { sel = d.SelectionRange; } catch { }
            page = sel == null || sel.Count == 0;
            if (page)
            {
                foreach (var layer in LinesGeometry.UsableLayers(d.ActivePage))
                    foreach (Shape s in layer.Shapes) Walk(s, list);
            }
            else foreach (Shape s in sel) Walk(s, list);
            return list;
        }

        // every shape, groups too (an effect can sit on a group), inside groups and PowerClips
        private static void Walk(Shape s, List<Shape> into)
        {
            into.Add(s);
            try
            {
                if (s.Type == cdrShapeType.cdrGroupShape) foreach (Shape c in s.Shapes) Walk(c, into);
            }
            catch { }
            try
            {
                var pc = s.PowerClip;
                if (pc != null) foreach (Shape c in pc.Shapes) Walk(c, into);
            }
            catch { }
        }

        private static List<Effect> EffectsOf(Shape s)
        {
            var list = new List<Effect>();
            try { foreach (Effect e in s.Effects) list.Add(e); } catch { }
            return list;
        }

        private static cdrShapeType TypeOf(Shape s)
        {
            try { return s.Type; } catch { return cdrShapeType.cdrNoShape; }
        }

        // ------------------------------------------------------------------ bevels

        /// <summary>A bevel: CorelDRAW's Bevel effect, or an extrude used only for its bevel (the Chisel bevel tool's).</summary>
        private static bool IsBevel(Effect e)
        {
            try
            {
                if (e.Type == cdrEffectType.cdrCustomEffect)
                {
                    string id = null;
                    try { id = e.Custom.EffectID; } catch { }
                    return id != null && id.IndexOf("bevel", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (e.Type == cdrEffectType.cdrExtrude)
                {
                    var x = e.Extrude;
                    return x.UseBevel && x.ShowBevelOnly;
                }
            }
            catch { }
            return false;
        }

        /// <summary>Takes every bevel off the selection (or the page). One undo step.</summary>
        internal static void RemoveBevels(ToolArgs a)
        {
            const string title = "Remove bevels";
            bool page = false;
            int found = ToolKit.Look(d => Scope(d, out page).Sum(s => EffectsOf(s).Count(IsBevel) + (TypeOf(s) == cdrShapeType.cdrBevelGroupShape ? 1 : 0)));
            // Chisel bevels hidden with Hide effects count too: they are forgotten, so Show effects does not put them back
            int hidden = ToolKit.Look(d => EffectsToggle.CountHidden(Scope(d, out _), "chisel", walk: false));
            var where = page ? "on this page" : "in the selection";
            if (found == 0 && hidden == 0) { ToolDialogs.Info(title, "No bevels " + where + "."); return; }
            int removed = 0, forgot = 0;
            ToolKit.Run(title, d =>
            {
                var shapes = Scope(d, out _);
                foreach (var s in shapes)
                    foreach (var e in EffectsOf(s).Where(IsBevel))
                    {
                        try { e.Clear(); removed++; }
                        catch (Exception ex) { Log.Write("tools: bevel kept: " + ex.Message); }
                    }
                // bevel parts still there once their effect is gone (e.g. copied without the object they came from)
                foreach (var s in Scope(d, out _).Where(s => TypeOf(s) == cdrShapeType.cdrBevelGroupShape))
                {
                    try { s.Delete(); removed++; } catch { }
                }
                if (hidden > 0)
                {
                    forgot = EffectsToggle.Forget(Scope(d, out _), "chisel", walk: false);
                    EffectsToggle.Sync(d);
                }
            }, fast: false);
            Log.Write("tools: lettering.remove-bevels " + removed + " " + (page ? "page" : "selection") + ", hidden ones forgotten " + forgot);
            if (removed == 0 && forgot == 0) ToolDialogs.Info(title, "The bevels " + where + " could not be taken off. Use Effects > Clear Effect on them.");
        }

        // ------------------------------------------------------------------ effects

        private sealed class EffectCount
        {
            public int Lenses, Shadows, Bevels, Blends, Shaped, Clear, Transparent, Text, Kept;
            public int Total => Lenses + Shadows + Bevels + Blends + Shaped + Clear + Transparent + Text;
            /// <summary>Effects already counted or taken off (a blend or contour is listed by more than one shape).</summary>
            public readonly HashSet<string> Seen = new HashSet<string>();
            /// <summary>Effects that could not be taken off and are still there (counted as Kept once, at the end).</summary>
            public readonly HashSet<string> Failed = new HashSet<string>();
        }

        /// <summary>
        /// One name per effect: a blend or contour by its group (both control shapes list the same one), any other
        /// effect by its shape and type. Null when it cannot be told (then it is not skipped).
        /// </summary>
        private static string KeyOf(Shape s, Effect e, cdrEffectType t)
        {
            try
            {
                if (t == cdrEffectType.cdrBlend) return "blend:" + e.Blend.BlendGroup.StaticID;
                if (t == cdrEffectType.cdrContour) return "contour:" + e.Contour.ContourGroup.StaticID;
            }
            catch { }
            try { return s.StaticID + ":" + (int)t; } catch { return null; }
        }

        // false once the effect has gone (separated or cleared through another shape)
        private static bool Alive(Effect e)
        {
            try { var _ = e.Type; return true; } catch { return false; }
        }

        private static bool HasTransparency(Shape s)
        {
            try { return s.Transparency.Type != cdrTransparencyType.cdrNoTransparency; } catch { return false; }
        }

        // what would be taken off, without changing anything
        private static EffectCount Survey(List<Shape> shapes, bool keepText)
        {
            var n = new EffectCount();
            foreach (var s in shapes)
            {
                foreach (var e in EffectsOf(s))
                {
                    cdrEffectType t;
                    try { t = e.Type; } catch { continue; }
                    var key = KeyOf(s, e, t);
                    if (key != null && !n.Seen.Add(key)) continue;   // the other end of a blend: counted once
                    switch (t)
                    {
                        case cdrEffectType.cdrLens: n.Lenses++; break;
                        case cdrEffectType.cdrDropShadow:
                        case cdrEffectType.cdrInnerShadow: n.Shadows++; break;
                        case cdrEffectType.cdrExtrude:
                        case cdrEffectType.cdrCustomEffect: n.Bevels++; break;
                        case cdrEffectType.cdrBlend:
                        case cdrEffectType.cdrContour: n.Blends++; break;
                        case cdrEffectType.cdrEnvelope:
                        case cdrEffectType.cdrDistortion:
                        case cdrEffectType.cdrPerspective: n.Shaped++; break;
                    }
                }
                if (HasTransparency(s)) n.Transparent++;
                if (!keepText && ToolKit.IsText(s)) n.Text++;
            }
            return n;
        }

        // every shape of the selection, groups and PowerClip contents too
        private static List<Shape> InRange(ShapeRange sel)
        {
            var list = new List<Shape>();
            foreach (Shape s in sel)
            {
                try { var _ = s.Type; } catch { continue; }   // gone (separated with a blend)
                Walk(s, list);
            }
            return list;
        }

        /// <summary>How many effects <see cref="FlattenForCut"/> would take off the selection (0: Make cuttable skips that step).</summary>
        internal static int CutEffects(ShapeRange sel) => Survey(InRange(sel), true).Total;

        /// <summary>
        /// Make cuttable's first step (what the Remove effects tool did until toolbar round 2): takes the effects off the
        /// selection so it can be cut. Lenses, drop and inner shadows, bevels, extrusions and other effects are cleared;
        /// blends and contours become plain shapes; envelopes, distortions and perspective are made permanent (the shape
        /// keeps its look as curves); transparency is removed. Text stays text. Runs inside the caller's undo step (with
        /// Optimization off). Returns one sentence for the note, e.g. "Took off 2 shadows and 1 lens.".
        /// </summary>
        internal static string FlattenForCut(ShapeRange sel)
        {
            var done = new EffectCount();
            // a few passes: separating a blend or clearing an effect can uncover more
            for (int pass = 0; pass < 3; pass++)
            {
                bool changed = false;
                foreach (var s in InRange(sel)) changed |= Strip(s, done);
                if (!changed) break;
            }
            // what could not be taken off and is still there, each effect once
            done.Kept += done.Failed.Count;
            foreach (var s in InRange(sel))
            {
                try
                {
                    var t = TypeOf(s);
                    if (t == cdrShapeType.cdrDropShadowGroupShape || t == cdrShapeType.cdrBevelGroupShape || t == cdrShapeType.cdrExtrudeGroupShape)
                    { s.Delete(); done.Clear++; }
                }
                catch { }   // went with a shape deleted before it
            }
            Log.Write("tools: make cuttable effects: lenses " + done.Lenses + ", shadows " + done.Shadows + ", bevels " + done.Bevels + ", blends " + done.Blends
                      + ", shaped " + done.Shaped + ", transparency " + done.Transparent + ", kept " + done.Kept);
            var parts = new List<string>();
            void Say(int n, string one, string many) { if (n > 0) parts.Add(n + " " + (n == 1 ? one : many)); }
            Say(done.Lenses, "lens", "lenses");
            Say(done.Shadows, "shadow", "shadows");
            Say(done.Bevels + done.Clear, "bevel or extrusion", "bevels and extrusions");
            Say(done.Blends, "blend or contour made into shapes", "blends and contours made into shapes");
            Say(done.Shaped, "envelope or distortion made permanent", "envelopes and distortions made permanent");
            Say(done.Transparent, "see-through", "see-throughs");
            var msg = parts.Count == 0 ? "No effect could be taken off." : "Took off " + string.Join(", ", parts) + ".";
            if (done.Kept > 0) msg += " " + done.Kept + (done.Kept == 1 ? " effect was" : " effects were") + " left as before: Effects > Clear Effect takes it off by hand.";
            return msg;
        }

        // one shape's effects and transparency; true when something changed
        private static bool Strip(Shape s, EffectCount n)
        {
            bool changed = false, bake = false;
            foreach (var e in EffectsOf(s))
            {
                cdrEffectType t;
                try { t = e.Type; } catch { continue; }
                var key = KeyOf(s, e, t);
                if (key != null && n.Seen.Contains(key)) continue;   // taken off already (through the other end of a blend)
                try
                {
                    switch (t)
                    {
                        case cdrEffectType.cdrLens: e.Clear(); n.Lenses++; changed = true; break;
                        case cdrEffectType.cdrDropShadow:
                        case cdrEffectType.cdrInnerShadow: e.Clear(); n.Shadows++; changed = true; break;
                        case cdrEffectType.cdrExtrude:
                        case cdrEffectType.cdrCustomEffect: e.Clear(); n.Bevels++; changed = true; break;
                        case cdrEffectType.cdrBlend:
                        case cdrEffectType.cdrContour: e.Separate(); n.Blends++; changed = true; break;
                        case cdrEffectType.cdrEnvelope:
                        case cdrEffectType.cdrDistortion:
                        case cdrEffectType.cdrPerspective: bake = true; continue;
                        default: continue;
                    }
                    if (key != null) { n.Seen.Add(key); n.Failed.Remove(key); }
                }
                catch (Exception ex)
                {
                    // a stale effect (gone with the other end of a blend) is not a failure
                    if (Alive(e))
                    {
                        if (key != null) n.Failed.Add(key); else n.Kept++;
                    }
                    Log.Write("tools: effect kept: " + ex.Message);
                }
            }
            if (bake)
            {
                // converting to curves keeps the shape as it looks and drops the effect
                string key = null;
                try { key = "shaped:" + s.StaticID; } catch { }
                try { s.ConvertToCurves(); n.Shaped++; changed = true; if (key != null) n.Failed.Remove(key); }
                catch (Exception ex)
                {
                    if (key != null) n.Failed.Add(key); else n.Kept++;
                    Log.Write("tools: shaped effect kept: " + ex.Message);
                }
            }
            if (HasTransparency(s))
            {
                try { s.Transparency.ApplyNoTransparency(); n.Transparent++; changed = true; } catch { }
            }
            return changed;
        }
    }
}
