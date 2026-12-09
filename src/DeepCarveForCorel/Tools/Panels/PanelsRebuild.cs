using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Rebuild panel, from the Panel tab of the DeepCarve window (emblem plan 9.5 and 11.7, round 6, 2026-12-09; owner,
    /// revision 4: "rebuild the panel to take off rounds, or change from a double outline to a single or a sunk panel").
    /// The block shows the SELECTED panel's own values (its "DeepCarvePanelBuild" tag, or read from its pieces for an older
    /// panel) and rebuilds that panel with the values changed in the block. The shop's saved panel options are only
    /// changed by "Save as shop standard" (the old window fields changed them by mistake: plan 9.5, fixed here).
    /// One undo step (PanelsBuilder.Build). The panel keeps its id, its paint, its granite inside and its kind.
    /// </summary>
    internal static class PanelsRebuild
    {
        /// <summary>The selected panel as the Rebuild block sees it.</summary>
        internal sealed class Own
        {
            public PanelUnit Unit;
            /// <summary>The panel id its pieces share (null for a shape only marked as a panel by hand).</summary>
            public string Id;
            /// <summary>The panel's own build values (Offset is always 0: a rebuild builds where the panel is).</summary>
            public PanelsOptions Options;
            /// <summary>"rect" (square corners), "rounded" (a rectangle with corner radii), "scallop" (scalloped by Build
            /// panel) or "curve" (a drawn shape: arched, serpentine, rounds drawn in).</summary>
            public string Shape;
        }

        internal const string InSetWords = "Uncompound first: this panel is part of a compounded piece.";
        internal const string GroupWords = "The panel is in a group. Ungroup it first (Ctrl+U), then rebuild the panel.";

        // ------------------------------------------------------------------ reading (no changes)

        /// <summary>
        /// The panel of the selected shapes (a frost piece, a line, a cutting outline, a sunk panel's shadow or a marked
        /// panel; lettering is left aside), or null with <paramref name="problem"/> saying why. Reads only; call in
        /// ToolKit.Look (inches).
        /// </summary>
        internal static Own Find(IEnumerable<Shape> shapes, out string problem)
        {
            problem = null;
            var found = new List<Own>();
            foreach (var s in shapes ?? Enumerable.Empty<Shape>())
            {
                if (s == null) continue;
                if (InSet(s)) { problem = InSetWords; return null; }
                bool group = false;
                try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
                if (group)
                {
                    if (Emblems.IsSet(s) || Emblems.IsOriginal(s)) { problem = InSetWords; return null; }
                    try { if (ToolKit.Leaves(s).Any(PanelsModel.IsPiece)) { problem = GroupWords; return null; } } catch { }
                    continue;
                }
                if (!PanelsModel.IsPiece(s)) continue;
                if (PanelsModel.InGroup(s)) { problem = GroupWords; return null; }
                var own = Read(s);
                if (own == null) continue;
                if (!found.Any(f => f.Unit.Panel.StaticID == own.Unit.Panel.StaticID)) found.Add(own);
            }
            if (found.Count == 0) { problem = "Select a panel first."; return null; }
            if (found.Count > 1) { problem = "Select one panel to rebuild."; return null; }
            return found[0];
        }

        /// <summary>The panel a panel piece belongs to, with its own values, or null. Reads only (inches).</summary>
        internal static Own Read(Shape s)
        {
            if (s == null) return null;
            var units = PanelsModel.UnitsNear(s);
            if (units == null) return null;
            PanelUnit u = null;
            if (PanelsBuilder.IsShadow(s))
            {
                var sid = ToolKit.GetTag(s, PanelUnit.IdTag);
                if (!string.IsNullOrEmpty(sid)) u = units.FirstOrDefault(x => ToolKit.GetTag(x.Panel, PanelUnit.IdTag) == sid);
            }
            else
            {
                int id = s.StaticID;
                u = units.FirstOrDefault(x => x.Panel.StaticID == id) ?? units.FirstOrDefault(x => x.Rings.Any(r => r.StaticID == id));
            }
            if (u == null) return null;
            var o = OptionsOf(u);
            return new Own { Unit = u, Id = ToolKit.GetTag(u.Panel, PanelUnit.IdTag), Options = o, Shape = ShapeOf(u.Panel, o) };
        }

        /// <summary>The panel's own build values: its build tag, else read from its pieces (older panels), on top of the
        /// shop's saved options (anything unreadable). Offset is 0.</summary>
        internal static PanelsOptions OptionsOf(PanelUnit u)
        {
            var defaults = PanelsOptions.Saved();
            var o = PanelsOptions.FromJson(ToolKit.GetTag(u.Panel, PanelsOptions.BuildTag), defaults);
            if (o == null)
            {
                var specs = new List<PanelRingSpec>();
                foreach (var r in u.Rings) { try { specs.Add(PanelsModel.RingSpec(r, u.Box)); } catch { } }
                string edges = null;
                if (u.Type == "outline")
                {
                    var e = PanelsModel.Edges(u.Panel);
                    edges = e == null ? "" : PanelsModel.WriteEdges(e);
                }
                o = PanelsOptions.ReadOld(specs, ToolKit.GetTag(u.Panel, PanelUnit.ShapeTag), edges, defaults, ToolKit.GetTag(u.Panel, EngravingTypes.Tag));
            }
            o.Offset = 0;
            return o;
        }

        /// <summary>What the panel's outline is, for the Corners choice (see <see cref="Own.Shape"/>).</summary>
        internal static string ShapeOf(Shape panel, PanelsOptions o)
        {
            try
            {
                var spec = ToolKit.GetTag(panel, PanelUnit.ShapeTag);
                if (spec != null && spec.StartsWith("scallop;", StringComparison.Ordinal)) return "scallop";
                if (panel.Type == cdrShapeType.cdrRectangleShape)
                {
                    var r = panel.Rectangle;
                    bool rounds = r.RadiusUpperLeft > 1e-6 || r.RadiusUpperRight > 1e-6 || r.RadiusLowerLeft > 1e-6 || r.RadiusLowerRight > 1e-6;
                    return rounds ? "rounded" : "rect";
                }
                // a curve built on a rectangle (built inward, or a cutting outline): the build tag says so
                if (ToolKit.GetTag(panel, PanelsOptions.BuildTag) != null && o.Recreate) return o.Scallop ? "scallop" : "rect";
            }
            catch { }
            return "curve";
        }

        private static bool InSet(Shape s)
        {
            try
            {
                for (var p = s.ParentGroup; p != null; p = p.ParentGroup)
                    if (Emblems.IsSet(p) || Emblems.IsOriginal(p)) return true;
            }
            catch { }
            return false;
        }

        // ------------------------------------------------------------------ the block's values (pure)

        /// <summary>
        /// The values to rebuild with: the panel's own <paramref name="own"/>, changed by the block's
        /// <paramref name="draft"/> { type (a style word or type), hard, frost, bar (inches), corners ("square" | "scallop" |
        /// "drawn"), radius, rectangle (Make rectangle), filled (Cut as) }. Square takes off the rounds (owner Q10-3,
        /// 2026-12-08): a rectangle, a rounded rectangle or a scalloped panel is rebuilt on its box with square corners; a
        /// drawn curve keeps its outline unless Make rectangle is on. Throws ToolStop with plain words for a bad value. Pure.
        /// </summary>
        internal static PanelsOptions Apply(PanelsOptions own, JObject draft, string shape)
        {
            var o = (own ?? new PanelsOptions()).Clone();
            o.Offset = 0;
            draft = draft ?? new JObject();
            var t = draft["type"];
            if (t != null && t.Type == JTokenType.String)
                o.Type = WindowContract.PanelStyleType((string)t) ?? throw new ToolStop("Pick a panel line style from the list.");
            o.Hard = Length(draft["hard"], o.Hard, "line width", 0.001, 2);
            o.Frost = Length(draft["frost"], o.Frost, "steeled band", 0.001, 10);
            o.Bar = Length(draft["bar"], o.Bar, "bar", 0.001, 10);
            o.Radius = Length(draft["radius"], o.Radius, "scallop size", 0.01, 24);
            var f = draft["filled"];
            if (f != null && f.Type == JTokenType.Boolean) o.Filled = (bool)f;
            var c = draft["corners"];
            string corners = c != null && c.Type == JTokenType.String ? (string)c : (o.Scallop ? "scallop" : shape == "rounded" || shape == "curve" ? "drawn" : "square");
            if (corners != "square" && corners != "scallop" && corners != "drawn") throw new ToolStop("Pick Square or Scalloped corners.");
            bool rectangle = draft["rectangle"]?.Type == JTokenType.Boolean && (bool)draft["rectangle"];
            o.Scallop = corners == "scallop";
            // square corners = a rectangle on the panel's box; a drawn curve stays as drawn unless Make rectangle is on
            o.Recreate = rectangle || shape == "rect" || shape == "scallop" || (shape == "rounded" && corners != "drawn");
            return o;
        }

        private static double Length(JToken v, double fallback, string what, double min, double max)
        {
            if (v == null || v.Type == JTokenType.Null) return fallback;
            double d;
            if (v.Type == JTokenType.Float || v.Type == JTokenType.Integer) d = (double)v;
            else if (v.Type != JTokenType.String || !WindowUnits.TryParse((string)v, WindowUnits.Inch, out d, out var error))
                throw new ToolStop("Type the " + what + " as a number like 0.09.");
            var bad = WindowUnits.Check(d, min, max, what, WindowUnits.Inch);
            if (bad != null) throw new ToolStop(bad);
            return d;
        }

        // ------------------------------------------------------------------ rebuilding

        /// <summary>
        /// Rebuilds the selected panel with its own values changed by <paramref name="draft"/> (see <see cref="Apply"/>), as
        /// ONE undo step named <paramref name="undoName"/>. Lettering is not moved. Returns a note for the footer (null for
        /// none); <paramref name="cancelled"/> when the user said no to the "old panel lines" question (nothing changed).
        /// </summary>
        internal static string Rebuild(JObject draft, string undoName, out bool cancelled)
        {
            cancelled = false;
            var sel = ToolKit.Selection(1, "Select a panel first.");
            var own = ToolKit.Look(d =>
            {
                var shapes = new List<Shape>();
                foreach (Shape s in sel) shapes.Add(s);
                var r = Find(shapes, out var problem);
                if (r == null) throw new ToolStop(problem ?? "Select a panel first.");
                return r;
            });
            var o = Apply(own.Options, draft, own.Shape);
            o.Check();
            var keep = ToolKit.Look(d => Keep.Read(own));
            var range = ToolKit.Look(d =>
            {
                var r = ToolKit.App.CreateShapeRange();
                r.Add(own.Unit.Panel);
                foreach (var ring in own.Unit.Rings) r.Add(ring);
                return r;
            });
            var notes = new List<string>();
            var note = PanelsBuilder.Build(o, undoName, range, made => keep.PutBack(made, own.Id, o, notes));
            if (note == "") { cancelled = true; return null; }
            if (!string.IsNullOrEmpty(note)) notes.Insert(0, note);
            Log.Write("tools: panels: rebuilt " + o.Type + (o.Scallop ? " scalloped" : "") + (o.Recreate ? " on its box" : "") + (o.Filled ? "" : " as a cutting outline"));
            return notes.Count == 0 ? null : string.Join(" ", notes);
        }

        /// <summary>What the panel showed before the rebuild, put back on the new pieces (emblem plan 9.5 step 5): the paint
        /// of its lines (one paint stays one paint, also on lines a new style adds), the granite or finish shade of its frost
        /// piece, its kind and engraving type, and its id (so its "Emblem granite" shape and its place in an emblem stay).</summary>
        private sealed class Keep
        {
            string _paint;
            GraniteTag _granite;
            bool _ownGranite;
            int _k = -1;
            string _graniteTag, _kind, _engrave, _mark;

            internal static Keep Read(Own own)
            {
                var k = new Keep();
                var p = own.Unit.Panel;
                try
                {
                    foreach (var s in own.Unit.Rings.Concat(new[] { p }))
                    {
                        var name = EmblemColours.PaintName(s);
                        if (!string.IsNullOrEmpty(name)) { k._paint = name; break; }
                    }
                }
                catch { }
                try
                {
                    if (PanelsModel.PieceOf(p) == "panel")
                    {
                        k._ownGranite = EmblemColours.OwnGranite(p);
                        if (k._ownGranite) k._granite = FillsGranite.ReadTag(p);
                        else
                        {
                            k._k = ToolKit.GrayK(p);
                            k._graniteTag = ToolKit.GetTag(p, FillsGranite.TagName);
                        }
                    }
                }
                catch { }
                k._kind = ToolKit.GetTag(p, PanelUnit.KindTag);
                var e = ToolKit.GetTag(p, EngravingTypes.Tag);
                k._engrave = e == EngravingTypes.SunkPanel ? null : e;
                k._mark = ToolKit.GetTag(p, Emblems.Tag);
                return k;
            }

            internal void PutBack(List<Shape> made, string id, PanelsOptions o, List<string> notes)
            {
                var panel = made.FirstOrDefault(s => PanelsModel.PieceOf(s) == "panel");
                var outline = made.FirstOrDefault(s => PanelsModel.PieceOf(s) == "outline");
                var main = panel ?? outline;
                foreach (var s in made)
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(id)) ToolKit.SetTag(s, PanelUnit.IdTag, id);
                    }
                    catch { }
                }
                if (main != null)
                {
                    if (PanelUnit.IsKind(_kind)) ToolKit.SetTag(main, PanelUnit.KindTag, _kind);
                    if (_mark != null) ToolKit.SetTag(main, Emblems.Tag, _mark);
                    if (_engrave != null && o.Type != "sunk") EngravingTypes.Set(main, _engrave);
                }

                // the frost piece: the granite inside (the stone's, plan 9.4) or the finish shade it had
                if (panel != null)
                {
                    try
                    {
                        if (_ownGranite && _granite != null)
                        {
                            var g = FillsLibrary.Find(_granite.Key);
                            if (g == null || !(_granite.FinishValue is GraniteFinish f) || !EmblemColours.PutGranite(panel, g, f))
                                notes.Add("The granite inside could not be put back. Use Finish inside on the Emblem tab.");
                        }
                        else if (_k >= 0 && _k != FillsFinish.K(GraniteFinish.Frost) && FillsFinish.FromK(_k) != null)
                        {
                            panel.Fill.ApplyUniformFill(ToolKit.Shade(_k));
                            if (_graniteTag != null) ToolKit.SetTag(panel, FillsGranite.TagName, _graniteTag);
                        }
                        else if (_graniteTag != null) ToolKit.SetTag(panel, FillsGranite.TagName, _graniteTag);
                    }
                    catch (Exception ex) { Log.Write("tools: panels: rebuild: the frost piece's look not put back: " + ex.Message); }
                }
                else if (_ownGranite) notes.Add("A cutting outline has no steeled piece, so the granite inside was left off. Use Finish inside on the Emblem tab.");

                // the paint: on every line (rings are areas and take the fill paint; a cutting outline its line colour)
                if (!string.IsNullOrEmpty(_paint))
                {
                    var paint = FillsPaints.Find(_paint);
                    if (paint == null) return;
                    int n = 0;
                    foreach (var s in made.ToList())
                    {
                        var t = PanelsModel.PieceOf(s);
                        if (t != "ring" && t != "outline") continue;
                        try { n += EmblemColours.PaintLines(s, paint); }
                        catch (Exception ex) { Log.Write("tools: panels: rebuild: paint not put back: " + ex.Message); }
                    }
                    if (n == 0 && o.Type != "frost" && o.Type != "sunk") notes.Add("The panel's paint could not be put back.");
                }
            }
        }
    }
}
