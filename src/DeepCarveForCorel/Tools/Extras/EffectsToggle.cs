using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Hide effects / Show effects (Effects menu, toolbar round 2, owner 2026-12-06; replaced Remove effects). Hide takes the
    /// live effects off every page of the active drawing so the bare drawing shows, and keeps on each object exactly what was
    /// taken off; Show puts each effect back on the same object with the same settings. One undo step each.
    ///
    /// Covered (each can be read in full and made again through the CorelDRAW API):
    ///   - drop shadows (type, opacity, feather, feather type and edge, offset, color, perspective angle and stretch, fade,
    ///     merge mode);
    ///   - inner shadows (opacity, feather, feather type and edge, offset, color, merge mode, depth);
    ///   - the Chisel bevel V-cut look: a bevel-only extrude made the way Chisel bevel and V sunk make it (small back,
    ///     depth 1, vanishing point locked to the shape, object fill shading, not rotated): its colors, bevel depth, angle
    ///     and color, vanishing point and light;
    ///   - plain (uniform) see-through: its amount, merge mode and what it applies to (fill, outline or both).
    /// Not covered, left as they are (they cannot be read or made again exactly): lenses (the lens viewpoint and a frozen
    /// lens's contents are not readable), CorelDRAW's own Bevel effect (its settings are not readable), any other extrude,
    /// graded, pattern and texture see-through, and frozen see-through. Blends, contours, envelopes and text are never
    /// touched (Make cuttable flattens those for cutting).
    ///
    /// Where it is kept: a string property on each object (<see cref="ShapeTag"/>, JSON) holds what was taken off it, so
    /// it is saved in the .cdr and survives closing and opening the drawing; a document property (<see cref="DocTag"/>)
    /// says the drawing has hidden effects, for the caption.
    ///
    /// Undo (review 2026-12-06): shape and document properties are not taken back by CorelDRAW's Undo (SbLinks.cs note,
    /// 2026-12-05), so the records are never deleted by Show. Show marks each record it put back as showing ("on": true);
    /// the next Hide replaces them. A click first compares the records with the objects themselves:
    ///   - a hidden record whose effect is missing: still hidden, Show puts it back;
    ///   - a showing record whose effect is missing: an Undo of Show (or the effect was deleted by hand, maybe days ago:
    ///     the records are kept with the drawing, owner 2026-12-06 Q9 (b)): the user is told "N shadows ... shown earlier
    ///     are gone (Undo, or deleted by hand)" and picks Leave them off (first button: forget them and hide) or Put them back;
    ///   - a hidden record whose effect is there again: an Undo of Hide: the record is dropped, nothing is hidden twice.
    /// The document mark is set again from the records after every click (<see cref="Sync"/>), so a stale mark (pasted
    /// objects, deleted objects, an Undo) is fixed by the next click.
    /// </summary>
    internal static class EffectsToggle
    {
        internal const string Id = "extras.effects-toggle";
        internal const string ShapeTag = "DeepCarveHiddenEffects";
        internal const string DocTag = "DeepCarveEffectsHidden";
        private const string HideCaption = "Hide effects", ShowCaption = "Show effects";

        /// <summary>The caption for the active drawing: Show effects while it has hidden effects, else Hide effects. The
        /// last look at its objects wins (after it was opened, came to the front, or had objects pasted, drawn or deleted);
        /// the document mark is used only when it was never looked at. Asked when the menu opens and when the DeepCarve
        /// window or Tools docker loads its captions, never inside CorelDRAW's events.</summary>
        internal static string Caption()
        {
            try
            {
                var d = ToolKit.App?.ActiveDocument;
                if (d == null) return HideCaption;
                // objects were added or deleted since the last look (fix 2026-12-07): look at the drawing in front now
                if (_lookAgain && !ToolKit.Running) LookNow(d);
                lock (_seen) { if (_seen.TryGetValue(DocKey(d), out var hidden)) return hidden ? ShowCaption : HideCaption; }
                if (ToolKit.GetDocTag(d, DocTag) == "1") return ShowCaption;
            }
            catch { }
            return HideCaption;
        }

        // set from CorelDRAW's shape created / deleted events with no COM read (a paste into the drawing in front); the
        // next Caption looks at the drawing in front once and forgets the other drawings' looks (each is looked at again
        // when it comes to the front)
        private static volatile bool _lookAgain;

        private static void LookNow(Document d)
        {
            _lookAgain = false;
            try
            {
                bool hidden = Survey(d).Pending > 0;
                string key = DocKey(d);
                lock (_seen) { _seen.Clear(); _seen[key] = hidden; }
            }
            catch (Exception ex) { Log.Write("tools: effects caption not looked at again: " + ex.Message); }
        }

        // ------------------------------------------------------------------ caption resync (bugs batch, 2026-12-07)
        // The document mark alone is wrong after hidden objects are pasted from another drawing (until the first click).
        // When a drawing is opened, or comes to the front with no look yet, its objects are looked at once CorelDRAW is idle
        // (never inside CorelDRAW's own notification: no COM reads in the event callback), and whether it has hidden effects
        // is kept here in memory. Objects created or deleted (a paste into the drawing in front) only set a flag; the next
        // time the caption is asked, the drawing in front is looked at once. Nothing is written to the drawing (no undo
        // step, the drawing is not marked as changed).

        private static readonly Dictionary<string, bool> _seen = new Dictionary<string, bool>();
        private static bool _watching, _resyncQueued;

        private static string DocKey(Document d)
        {
            try { return string.IsNullOrEmpty(d.FullFileName) ? "~" + d.Name : d.FullFileName; } catch { return "?"; }
        }

        /// <summary>Starts the caption resync on open / activate (once; ToolCatalog.StartHooks).</summary>
        internal static void Watch()
        {
            if (_watching) return;
            _watching = true;
            DocumentEvents.Opened += (d, file) => ResyncSoon();
            DocumentEvents.Activated += d => ResyncSoon(false);
            // no COM read here either: forget everything; the drawing that comes to the front next is looked at again
            DocumentEvents.Closing += d => { lock (_seen) _seen.Clear(); };
            // pasted, drawn or deleted objects: only a flag, no COM read (looked at when the caption is next asked)
            DocumentEvents.ShapeCreated += (d, s) => _lookAgain = true;
            DocumentEvents.ShapesDeleted += (d, n) => _lookAgain = true;
            DocumentEvents.ShapeChanged += (d, s, scope) => _lookAgain = true;   // an Undo may raise only this
        }

        // opened: always looked at. Brought to the front: looked at only when it has no look yet or objects changed since
        // (fix 2026-12-07: switching between big drawings does not walk them each time)
        private static bool _resyncAlways;

        private static void ResyncSoon(bool always = true)
        {
            if (always) _resyncAlways = true;
            if (_resyncQueued) return;
            _resyncQueued = true;
            try
            {
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    _resyncQueued = false;
                    bool always = _resyncAlways;
                    _resyncAlways = false;
                    if (ToolKit.Running) return;   // a tool's own click ends with Sync
                    try
                    {
                        var d = ToolKit.App?.ActiveDocument;
                        if (d == null) return;
                        if (_lookAgain) { LookNow(d); return; }
                        string key = DocKey(d);
                        if (!always) lock (_seen) { if (_seen.ContainsKey(key)) return; }
                        bool hidden = Survey(d).Pending > 0;
                        lock (_seen) _seen[key] = hidden;
                    }
                    catch (Exception ex) { Log.Write("tools: effects caption not resynced: " + ex.Message); }
                }));
            }
            catch (Exception ex) { _resyncQueued = false; Log.Write("tools: effects caption resync not queued: " + ex.Message); }
        }

        internal static void Run(ToolArgs a)
        {
            var st = ToolKit.Look(Survey);
            bool marked = ToolKit.Look(d => ToolKit.GetDocTag(d, DocTag) == "1");
            if (st.Pending > 0)
            {
                if (!marked)
                {
                    // hidden effects the button did not know about (objects pasted from another drawing)
                    int pick = ToolDialogs.Choose(ShowCaption, Effects(st.Pending) + " in this drawing " + (st.Pending == 1 ? "was" : "were") +
                        " hidden, maybe in another drawing they were copied from. Put them back, or forget them and hide the effects that are showing?",
                        "Put them back", "Forget them and hide");
                    if (pick < 0) return;
                    if (pick == 1) { Hide(); return; }
                }
                Show(false);
                return;
            }
            if (st.Lost > 0)
            {
                // effects Show put back that are gone now (an Undo of Show, or deleted by hand, maybe days ago: the notes are kept
                // with the drawing, owner 2026-12-06 Q9 (b)). Leaving them off is the first (navy) button. Choose sets no Enter
                // default, so Enter alone does not pick either answer.
                int pick = ToolDialogs.Choose(marked ? ShowCaption : HideCaption, Gone(st) + " shown earlier " + (st.Lost == 1 ? "is" : "are") +
                    " gone (Undo, or deleted by hand). Leave " + (st.Lost == 1 ? "it" : "them") + " off and hide the effects that are showing, or put " +
                    (st.Lost == 1 ? "it" : "them") + " back?",
                    "Leave " + (st.Lost == 1 ? "it" : "them") + " off", "Put " + (st.Lost == 1 ? "it" : "them") + " back");
                if (pick < 0) return;
                if (pick == 1) { Show(true); return; }
                Hide();
                return;
            }
            if (st.Stale > 0 && marked)
            {
                // an Undo of Hide put the effects back but not the records: nothing to hide again, just set the records right
                ToolKit.Run(ShowCaption, d => { foreach (var t in Tagged(d)) Save(t.Shape, t.Fx.Where(r => On(r) || !Has(t.Shape, Kind(r))).ToList()); Sync(d); }, fast: false);
                ToolDialogs.Info(ShowCaption, "The effects are already showing (an Undo put them back). The button says Hide effects again.");
                return;
            }
            Hide();
        }

        private static string Effects(int n) => n + (n == 1 ? " effect" : " effects");

        /// <summary>The lost effects in plain words by kind, e.g. "2 shadows and 1 bevel".</summary>
        private static string Gone(State st)
        {
            var parts = new List<string>();
            void Add(int n, string one, string many) { if (n > 0) parts.Add(n + " " + (n == 1 ? one : many)); }
            Add(st.LostShadows, "shadow", "shadows");
            Add(st.LostInner, "inner shadow", "inner shadows");
            Add(st.LostBevels, "bevel", "bevels");
            Add(st.LostSee, "see-through", "see-throughs");
            int other = st.Lost - st.LostShadows - st.LostInner - st.LostBevels - st.LostSee;
            Add(other, "effect", "effects");
            if (parts.Count == 0) return Effects(st.Lost);
            if (parts.Count == 1) return parts[0];
            return string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        // ------------------------------------------------------------------ records

        private static string Kind(JObject r) => (string)r["k"];
        private static bool On(JObject r) => (bool?)r["on"] == true;

        /// <summary>Whether the object has that kind of effect now (unknown kinds count as there, so nothing is done with them).</summary>
        private static bool Has(Shape s, string kind)
        {
            try
            {
                switch (kind)
                {
                    case "shadow": return s.Effects.DropShadowEffect != null;
                    case "inner": return s.Effects.InnerShadowEffect != null;
                    case "chisel": return s.Effects.ExtrudeEffect != null;
                    case "see": return s.Transparency.Type != cdrTransparencyType.cdrNoTransparency;
                }
            }
            catch { return false; }
            return true;
        }

        private static List<JObject> RecordsOf(Shape s)
        {
            var text = ToolKit.GetTag(s, ShapeTag);
            if (text == null) return null;
            try { return (((JArray)JObject.Parse(text)["fx"]) ?? new JArray()).OfType<JObject>().ToList(); }
            catch (Exception ex) { Log.Write("tools: hidden effects not read: " + ex.Message); return new List<JObject>(); }
        }

        private static void Save(Shape s, List<JObject> records)
        {
            try
            {
                ToolKit.SetTag(s, ShapeTag, records == null || records.Count == 0 ? null
                    : new JObject { ["v"] = 2, ["fx"] = new JArray(records) }.ToString(Newtonsoft.Json.Formatting.None));
            }
            catch (Exception ex) { Log.Write("tools: hidden effects not saved: " + ex.Message); }
        }

        private sealed class Tag
        {
            public Shape Shape; public Layer Layer; public List<JObject> Fx;
        }

        // every object carrying effect records, on any layer of any page (also a layer locked or hidden since)
        private static List<Tag> Tagged(Document d)
        {
            var list = new List<Tag>();
            foreach (Page p in d.Pages)
                foreach (Layer layer in p.Layers)
                {
                    try { if (layer.IsSpecialLayer) continue; } catch { continue; }
                    var all = new List<Shape>();
                    foreach (Shape s in layer.Shapes) Walk(s, all);
                    foreach (var s in all)
                    {
                        var fx = RecordsOf(s);
                        if (fx != null) list.Add(new Tag { Shape = s, Layer = layer, Fx = fx });
                    }
                }
            return list;
        }

        private sealed class State
        {
            public int Pending, Lost, Stale;
            public int LostShadows, LostInner, LostBevels, LostSee;   // Lost by kind, for the question's words
        }

        private static State Survey(Document d)
        {
            var st = new State();
            foreach (var t in Tagged(d))
                foreach (var r in t.Fx)
                {
                    bool has = Has(t.Shape, Kind(r)), on = On(r);
                    if (!on && !has) st.Pending++;
                    else if (on && !has)
                    {
                        st.Lost++;
                        switch (Kind(r))
                        {
                            case "shadow": st.LostShadows++; break;
                            case "inner": st.LostInner++; break;
                            case "chisel": st.LostBevels++; break;
                            case "see": st.LostSee++; break;
                        }
                    }
                    else if (!on && has) st.Stale++;
                }
            return st;
        }

        /// <summary>Sets the document mark (the caption) from the records: on while any effect is still hidden.</summary>
        internal static void Sync(Document d)
        {
            try
            {
                bool hidden = Survey(d).Pending > 0;
                ToolKit.SetDocTag(d, DocTag, hidden ? "1" : null);
                lock (_seen) _seen[DocKey(d)] = hidden;
            }
            catch (Exception ex) { Log.Write("tools: effects mark not set: " + ex.Message); }
        }

        /// <summary>
        /// Forgets the hidden effects kept on these shapes (and inside them when <paramref name="walk"/>): all of them, or
        /// only one kind ("chisel" for Remove bevels). For tools that take effects away for good (Make cuttable, Remove
        /// bevels), so a later Show effects does not put them back. Call inside the tool's undo step, then <see cref="Sync"/>.
        /// Returns how many hidden effects were forgotten.
        /// </summary>
        internal static int Forget(IEnumerable<Shape> shapes, string kind = null, bool walk = true)
        {
            int n = 0;
            var all = new List<Shape>();
            foreach (var s in shapes) { if (walk) Walk(s, all); else all.Add(s); }
            foreach (var s in all)
            {
                var fx = RecordsOf(s);
                if (fx == null) continue;
                var keep = fx.Where(r => kind != null && Kind(r) != kind).ToList();
                n += fx.Count(r => !On(r) && !keep.Contains(r));
                Save(s, keep);
            }
            return n;
        }

        /// <summary>How many hidden (not showing) effects these shapes keep (of one kind, or all).</summary>
        internal static int CountHidden(IEnumerable<Shape> shapes, string kind = null, bool walk = true)
        {
            int n = 0;
            var all = new List<Shape>();
            foreach (var s in shapes) { if (walk) Walk(s, all); else all.Add(s); }
            foreach (var s in all)
            {
                var fx = RecordsOf(s);
                if (fx != null) n += fx.Count(r => !On(r) && (kind == null || Kind(r) == kind) && !Has(s, Kind(r)));
            }
            return n;
        }

        // ------------------------------------------------------------------ where

        // every object on the page's layers a tool may change (visible, unlocked, not master or our mark layers),
        // groups too (an effect can sit on a group), inside groups and PowerClips
        private static List<Shape> Usable(Document d)
        {
            var list = new List<Shape>();
            foreach (Page p in d.Pages)
                foreach (var layer in LinesGeometry.UsableLayers(p))
                    foreach (Shape s in layer.Shapes) Walk(s, list);
            return list;
        }

        // objects on the layers Hide leaves alone (hidden or locked layers), for the note
        private static List<Shape> NotUsable(Document d)
        {
            var list = new List<Shape>();
            foreach (Page p in d.Pages)
            {
                var usable = new HashSet<Layer>(LinesGeometry.UsableLayers(p));
                foreach (Layer layer in p.Layers)
                {
                    try { if (layer.IsSpecialLayer || layer.Master || usable.Contains(layer)) continue; } catch { continue; }
                    foreach (Shape s in layer.Shapes) Walk(s, list);
                }
            }
            return list;
        }

        private static void Walk(Shape s, List<Shape> into)
        {
            var t = TypeOf(s);
            // the shadow / bevel / extrude parts themselves: their effect is read through the object they belong to
            if (t == cdrShapeType.cdrDropShadowGroupShape || t == cdrShapeType.cdrBevelGroupShape || t == cdrShapeType.cdrExtrudeGroupShape) return;
            into.Add(s);
            try { if (t == cdrShapeType.cdrGroupShape) foreach (Shape c in s.Shapes) Walk(c, into); } catch { }
            try
            {
                var pc = s.PowerClip;
                if (pc != null) foreach (Shape c in pc.Shapes) Walk(c, into);
            }
            catch { }
        }

        private static cdrShapeType TypeOf(Shape s)
        {
            try { return s.Type; } catch { return cdrShapeType.cdrNoShape; }
        }

        private static bool Locked(Shape s)
        {
            try { return s.Locked; } catch { return false; }
        }

        // the groups and PowerClip containers above the object that are locked (changing the object inside them fails)
        private static List<Shape> LockedParents(Shape s)
        {
            var list = new List<Shape>();
            var at = s;
            for (int i = 0; i < 50 && at != null; i++)
            {
                Shape up = null;
                try { up = at.ParentGroup; } catch { }
                if (up == null) { try { up = at.PowerClipParent; } catch { } }
                if (up == null) break;
                if (Locked(up)) list.Add(up);
                at = up;
            }
            return list;
        }

        // ------------------------------------------------------------------ hide

        private sealed class Count
        {
            public int Shadows, Inner, Bevels, SeeThrough, Objects, Locked, Kept, Off;
            public int Total => Shadows + Inner + Bevels + SeeThrough;
        }

        /// <summary>
        /// Hides the effects that are showing. Records already kept (showing ones, ones an Undo made stale, or ones the user
        /// chose to forget) are replaced: after Hide, the records are exactly what this Hide took off.
        /// </summary>
        private static void Hide()
        {
            const string title = "Hide effects";
            var plan = ToolKit.Look(d =>
            {
                var c = new Count();
                foreach (var s in Usable(d))
                {
                    var n = Read(s).Count;
                    if (n == 0) continue;
                    if (Locked(s) || LockedParents(s).Count > 0) c.Locked++; else c.Objects++;
                }
                foreach (var s in NotUsable(d)) c.Off += Read(s).Count;
                return c;
            });
            bool records = ToolKit.Look(d => Tagged(d).Count > 0 || ToolKit.GetDocTag(d, DocTag) != null);
            if (plan.Objects == 0)
            {
                // nothing to hide: only the old records and the mark are set right
                if (records) ToolKit.Run(title, d => { foreach (var t in Tagged(d)) Save(t.Shape, null); Sync(d); }, fast: false);
                ToolDialogs.Info(title, plan.Locked > 0
                    ? "The only shadows, Chisel bevels and see-through in this drawing are on locked objects. Unlock them first."
                    : "There are no shadows, Chisel bevels or see-through to hide on the layers you can change in this drawing." +
                      (plan.Off > 0 ? " " + Effects(plan.Off) + " on hidden or locked layers " + (plan.Off == 1 ? "was" : "were") + " left showing." : "") +
                      " (Lenses, CorelDRAW's own bevels and graded see-through are not hidden: they could not be put back exactly.)");
                return;
            }
            var done = new Count();
            ToolKit.Run(title, d =>
            {
                foreach (var t in Tagged(d)) Save(t.Shape, null);
                foreach (var s in Usable(d))
                {
                    if (Locked(s) || LockedParents(s).Count > 0) continue;
                    var found = Read(s);
                    if (found.Count == 0) continue;
                    var taken = new List<JObject>();
                    foreach (var (rec, effect) in found)
                    {
                        try
                        {
                            if (effect != null) effect.Clear();
                            else s.Transparency.ApplyNoTransparency();
                            taken.Add(rec);
                            Tally(done, Kind(rec));
                        }
                        catch (Exception ex) { done.Kept++; Log.Write("tools: effect not hidden: " + ex.Message); }
                    }
                    if (taken.Count == 0) continue;
                    Save(s, taken);
                    done.Objects++;
                }
                Sync(d);
            }, fast: false);
            Log.Write("tools: effects hidden: shadows " + done.Shadows + ", inner " + done.Inner + ", chisel bevels " + done.Bevels
                      + ", see-through " + done.SeeThrough + " on " + done.Objects + " objects; kept " + done.Kept + ", locked " + plan.Locked + ", on hidden or locked layers " + plan.Off);
            var notes = new List<string>();
            if (done.Kept > 0) notes.Add(Effects(done.Kept) + " could not be taken off and " + (done.Kept == 1 ? "is" : "are") + " still showing.");
            if (plan.Locked > 0) notes.Add(plan.Locked + (plan.Locked == 1 ? " locked object keeps its" : " locked objects keep their") + " effects.");
            if (plan.Off > 0) notes.Add(Effects(plan.Off) + " on hidden or locked layers " + (plan.Off == 1 ? "was" : "were") + " left showing.");
            if (notes.Count > 0) ToolDialogs.Info(title, string.Join("\n\n", notes));
        }

        /// <summary>What can be hidden on one object, each with the effect to clear (null: the see-through).</summary>
        private static List<(JObject Rec, Effect Effect)> Read(Shape s)
        {
            var list = new List<(JObject, Effect)>();
            Effects fx = null;
            try { fx = s.Effects; } catch { }
            if (fx != null)
            {
                foreach (Effect e in fx)
                {
                    cdrEffectType t;
                    try { t = e.Type; } catch { continue; }
                    JObject rec = null;
                    try
                    {
                        switch (t)
                        {
                            case cdrEffectType.cdrDropShadow: rec = ReadShadow(e.DropShadow); break;
                            case cdrEffectType.cdrInnerShadow: rec = ReadInner(e.InnerShadow); break;
                            case cdrEffectType.cdrExtrude: rec = ReadChisel(s, e.Extrude); break;
                        }
                    }
                    catch (Exception ex) { rec = null; Log.Write("tools: effect not read, left showing: " + ex.Message); }
                    if (rec != null) list.Add((rec, e));
                }
            }
            try
            {
                var tr = s.Transparency;
                if (tr.Type == cdrTransparencyType.cdrUniformTransparency && !tr.Frozen)
                    list.Add((new JObject
                    {
                        ["k"] = "see", ["uniform"] = tr.Uniform, ["merge"] = (int)tr.MergeMode, ["to"] = (int)tr.AppliedTo
                    }, null));
            }
            catch { }
            return list;
        }

        private static JObject ReadShadow(EffectDropShadow x) => new JObject
        {
            ["k"] = "shadow", ["type"] = (int)x.Type, ["opacity"] = x.Opacity, ["feather"] = x.Feather,
            ["ftype"] = (int)x.FeatherType, ["fedge"] = (int)x.FeatherEdge, ["dx"] = x.OffsetX, ["dy"] = x.OffsetY,
            ["color"] = x.Color.ToString(), ["pangle"] = x.PerspectiveAngle, ["pstretch"] = x.PerspectiveStretch,
            ["fade"] = x.Fade, ["merge"] = (int)x.MergeMode
        };

        private static JObject ReadInner(EffectInnerShadow x) => new JObject
        {
            ["k"] = "inner", ["opacity"] = x.Opacity, ["feather"] = x.Feather, ["ftype"] = (int)x.FeatherType,
            ["fedge"] = (int)x.FeatherEdge, ["dx"] = x.OffsetX, ["dy"] = x.OffsetY, ["color"] = x.Color.ToString(),
            ["merge"] = (int)x.MergeMode, ["depth"] = x.Depth
        };

        // only a bevel-only extrude made the way Chisel bevel makes it (TextGeometry.ExtrudeBevel): anything else stays
        private static JObject ReadChisel(Shape s, EffectExtrude x)
        {
            if (!x.UseBevel || !x.ShowBevelOnly) return null;
            if (x.Type != cdrExtrudeType.cdrExtrudeSmallBack || x.Depth != 1 || x.Shading != cdrExtrudeShading.cdrExtrudeObjectFill) return null;
            if (Math.Abs(x.AngleX) > 1e-6 || Math.Abs(x.AngleY) > 1e-6 || Math.Abs(x.AngleZ) > 1e-6) return null;
            var vp = x.VanishingPoint;
            if (vp.Type != cdrExtrudeVPType.cdrVPLockedToShape) return null;
            var rec = new JObject
            {
                ["k"] = "chisel",
                // the vanishing point from the object's center, so it follows an object moved while its bevel was hidden
                ["vpx"] = vp.PositionX - s.CenterX, ["vpy"] = vp.PositionY - s.CenterY,
                ["base"] = x.BaseColor.ToString(), ["shading"] = x.ShadingColor.ToString(),
                ["bdepth"] = x.BevelDepth, ["bangle"] = x.BevelAngle, ["bcolor"] = x.BevelColor.ToString(),
                ["useext"] = x.UseExtrudeColorForBevel
            };
            // the extrude's lights (CorelDRAW has three, numbered 1 to 3): each one that is on, with its place and strength
            var lights = new JArray();
            for (int i = 1; i <= 3; i++)
            {
                try
                {
                    if (x.get_LightPresent(i))
                        lights.Add(new JObject { ["i"] = i, ["pos"] = (int)x.get_LightPosition(i), ["int"] = x.get_LightIntensity(i) });
                }
                catch { }
            }
            rec["lights"] = lights;
            return rec;
        }

        // ------------------------------------------------------------------ show

        /// <summary>
        /// Puts the hidden effects back (and the showing ones an Undo took off again, when <paramref name="lost"/>). Each one
        /// put back stays recorded as showing, so an Undo of this step can be found and mended by the next click.
        /// </summary>
        private static void Show(bool lost)
        {
            const string title = "Show effects";
            var done = new Count();
            int skipped = 0;
            ToolKit.Run(title, d =>
            {
                foreach (var t in Tagged(d))
                {
                    var s = t.Shape;
                    var want = t.Fx.Where(r => (!On(r) || lost) && !Has(s, Kind(r))).ToList();
                    var keep = new List<JObject>();
                    foreach (var r in t.Fx)
                    {
                        if (want.Contains(r)) continue;
                        if (On(r)) keep.Add(r);           // showing already: kept to find an Undo later
                        else skipped++;                   // hidden, but the effect is there again (an Undo of Hide): dropped
                    }
                    if (want.Count == 0) { Save(s, keep); continue; }

                    // a layer, object, group or PowerClip locked since the effects were hidden is opened for this and locked again
                    bool layerLocked = false, shapeLocked = false;
                    var parents = new List<Shape>();
                    try { layerLocked = !t.Layer.Editable; if (layerLocked) t.Layer.Editable = true; } catch { }
                    try { shapeLocked = s.Locked; if (shapeLocked) s.Locked = false; } catch { }
                    foreach (var p in LockedParents(s)) { try { p.Locked = false; parents.Add(p); } catch { } }
                    try
                    {
                        bool any = false;
                        foreach (var r in want)
                        {
                            try
                            {
                                if (Put(s, r, ref skipped)) { Tally(done, Kind(r)); any = true; }
                                r["on"] = true;
                                keep.Add(r);
                            }
                            catch (Exception ex)
                            {
                                r.Remove("on");
                                keep.Add(r);
                                done.Kept++;
                                Log.Write("tools: hidden effect not put back: " + ex.Message);
                            }
                        }
                        Save(s, keep);
                        if (any) done.Objects++;
                    }
                    finally
                    {
                        if (shapeLocked) { try { s.Locked = true; } catch { } }
                        for (int i = parents.Count - 1; i >= 0; i--) { try { parents[i].Locked = true; } catch { } }
                        if (layerLocked) { try { t.Layer.Editable = false; } catch { } }
                    }
                }
                Sync(d);
            }, fast: false);
            Log.Write("tools: effects shown: shadows " + done.Shadows + ", inner " + done.Inner + ", chisel bevels " + done.Bevels
                      + ", see-through " + done.SeeThrough + " on " + done.Objects + " objects; not put back " + done.Kept + ", already there " + skipped);
            if (done.Kept > 0)
            {
                int pick = ToolDialogs.Choose(title, Effects(done.Kept) + " could not be put back (see " + Log.FilePath + "). " +
                    "Keep " + (done.Kept == 1 ? "it" : "them") + " for the next Show effects, or forget " + (done.Kept == 1 ? "it" : "them") +
                    " so the button can hide effects again?", "Keep for next time", "Forget " + (done.Kept == 1 ? "it" : "them"));
                if (pick == 1)
                    ToolKit.Run("Forget hidden effects", d =>
                    {
                        foreach (var t in Tagged(d)) Save(t.Shape, t.Fx.Where(r => On(r) || Has(t.Shape, Kind(r))).ToList());
                        Sync(d);
                    }, fast: false);
            }
            else if (done.Total == 0)
                ToolDialogs.Info(title, "Nothing was put back: the effects were already showing.");
        }

        private static void Tally(Count c, string kind)
        {
            switch (kind)
            {
                case "shadow": c.Shadows++; break;
                case "inner": c.Inner++; break;
                case "chisel": c.Bevels++; break;
                case "see": c.SeeThrough++; break;
            }
        }

        /// <summary>
        /// Puts one remembered effect back. False when the object already has that kind of effect again (e.g. after an undo
        /// put it back while the mark stayed): the record is then simply dropped, so nothing is doubled.
        /// </summary>
        private static bool Put(Shape s, JObject r, ref int skipped)
        {
            var fx = s.Effects;
            switch ((string)r["k"])
            {
                case "shadow":
                    if (fx.DropShadowEffect != null) { skipped++; return false; }
                    s.CreateDropShadow((cdrDropShadowType)(int)r["type"], (int)r["opacity"], (int)r["feather"], (double)r["dx"], (double)r["dy"],
                        ColorOf((string)r["color"]), (cdrFeatherType)(int)r["ftype"], (cdrEdgeType)(int)r["fedge"],
                        (double)r["pangle"], (double)r["pstretch"], (int)r["fade"], (cdrMergeMode)(int)r["merge"]);
                    return true;
                case "inner":
                    if (fx.InnerShadowEffect != null) { skipped++; return false; }
                    s.CreateInnerShadow((int)r["opacity"], (int)r["feather"], (double)r["dx"], (double)r["dy"], ColorOf((string)r["color"]),
                        (cdrFeatherType)(int)r["ftype"], (cdrEdgeType)(int)r["fedge"], (cdrMergeMode)(int)r["merge"], (double)r["depth"]);
                    return true;
                case "chisel":
                    if (fx.ExtrudeEffect != null) { skipped++; return false; }
                    // CorelDRAW fails CreateExtrude while Optimization is on (see TextGeometry.ExtrudeBevel): Run is not fast here
                    var e = s.CreateExtrude(cdrExtrudeType.cdrExtrudeSmallBack, cdrExtrudeVPType.cdrVPLockedToShape,
                        s.CenterX + (double)r["vpx"], s.CenterY + (double)r["vpy"], 1, cdrExtrudeShading.cdrExtrudeObjectFill,
                        ColorOf((string)r["base"]), ColorOf((string)r["shading"]), (double)r["bdepth"], (double)r["bangle"], ColorOf((string)r["bcolor"]), true);
                    try { e.Extrude.UseExtrudeColorForBevel = (bool)r["useext"]; } catch { }
                    if (r["lights"] is JArray lights)
                        foreach (var l in lights)
                        {
                            try { e.Extrude.SetLight((int)l["i"], (cdrExtrudeLightPosition)(int)l["pos"], (int)l["int"]); }
                            catch (Exception ex) { Log.Write("effects: a light of a chisel bevel was not put back: " + ex.Message); }
                        }
                    return true;
                case "see":
                    var tr = s.Transparency;
                    if (tr.Type != cdrTransparencyType.cdrNoTransparency) { skipped++; return false; }
                    tr.ApplyUniformTransparency((int)r["uniform"]);
                    tr = s.Transparency;
                    try { tr.MergeMode = (cdrMergeMode)(int)r["merge"]; } catch { }
                    try { tr.AppliedTo = (cdrTransparencyAppliedTo)(int)r["to"]; } catch { }
                    return true;
                default:
                    throw new InvalidOperationException("unknown hidden effect " + (string)r["k"]);
            }
        }

        private static Color ColorOf(string text)
        {
            var c = new Color();
            if (string.IsNullOrEmpty(text) || !c.StringAssign(text)) throw new InvalidOperationException("color not read back: " + text);
            return c;
        }
    }
}
