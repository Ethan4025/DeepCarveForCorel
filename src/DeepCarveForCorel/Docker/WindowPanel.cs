using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The DeepCarve window's own actions (panel "win", build plan 3.2): set one field, run an allowed tool, remember a
    /// place, and the read-only lists. Every change is ONE undo step named "DeepCarve: &lt;field&gt;" (ToolKit.Run, or the
    /// tool's own single step), re-reads the selection (no Shape is kept across messages), and answers in plain words.
    /// Throw <see cref="ToolStop"/> for "Can't change: &lt;reason&gt;".
    /// </summary>
    internal sealed class WindowPanel : IToolPanel
    {
        public string Name => "win";

        /// <summary>
        /// True when a non-read-only call changes the selected shapes, so a locked shape or layer in the selection refuses
        /// it (WindowBridge, for every such call, also above 200 shapes where Read collects no facts). Remembered values,
        /// page fields, Fit page and Set Grayscale / Bring back granite (whole drawing) do not need it.
        /// </summary>
        internal static bool TouchesSelection(string panel, string action, JObject args)
        {
            if (panel == "win")
            {
                switch (action)
                {
                    case "set":
                        {
                            var pageField = (string)args?["field"];
                            var flipWay = args?["value"]?.Type == JTokenType.String ? (string)args["value"] : null;
                            var field = WindowContract.Field(pageField, flipWay);
                            if (field == null || field.StartsWith("page.", StringComparison.Ordinal)) return false;
                            return !WindowAllow.RememberOnly.Contains(field);
                        }
                    case "run": return true;
                    default: return false;
                }
            }
            var key = panel + "." + action;
            // Save as shop standard (round 6, 2026-12-09) changes a saved setting only, never the selection
            return key != "fills.grey" && key != "fills.restore" && key != "panels.save";
        }

        /// <summary>Actions that change nothing in the drawing (allowed while the subscription is closed; no refresh after).</summary>
        public static readonly string[] ReadOnly = { "start", "fonts", "styles", "order", "remember", "openOrders", "openBuilder" };

        public object Handle(string action, JObject args)
        {
            switch (action)
            {
                case "start": return Start();   // also asked again when folders or catalogs changed (listsChanged)
                case "set":
                    {
                        var pageField = (string)args["field"];
                        if (WindowContract.NeverKeep(pageField)) args["keep"] = false;
                        var flipWay = args["value"]?.Type == JTokenType.String ? (string)args["value"] : null;
                        return Set(WindowContract.Field(pageField, flipWay), args["value"], args);
                    }
                case "run": return Run((string)args["tool"], (bool?)args["shift"] ?? false);
                case "remember": Remember((string)args["key"], args["value"]); return null;
                case "fonts": return new { list = WindowFonts.All() };
                case "styles":
                    {
                        var font = (string)args["font"];
                        return new { font, styles = WindowFonts.Styles(font) };
                    }
                case "order": return WindowOrder.ReadAsync();   // a Task: the bridge awaits it
                case "openOrders":
                    try { ToolKit.App?.FrameWork.ShowDocker(WindowDocker.OrdersDockerGuid); }
                    catch (Exception ex) { Log.Write("window: orders docker not shown: " + ex.Message); }
                    return null;
                case "openBuilder": ShapeBuilder.ShapeBuilderDocker.Show("edit"); return null;
                default:
                    throw new ToolStop("Unknown action " + action + ".");
            }
        }

        /// <summary>A finish on a whole panel, its lines and sections (the finish lock Locked; WindowBridge's fills.finish).</summary>
        internal static object PanelFinish(string finish)
        {
            var f = FillsFinish.Parse(finish);
            if (f == null || !FillsFinish.Picker.Contains(f.Value)) throw new ToolStop("Unknown finish.");
            return new { changed = "Finish", note = WindowQuiet.PanelFinish(f.Value, true) };
        }

        private static object Done(string changed, WindowDone r) => new { changed, partial = r.Changed, note = r.Note };

        // ------------------------------------------------------------------ start: lists sent once

        /// <summary>The "start" message: lists (granites, finishes, piece types, cuts, paints, font sets, page presets),
        /// tool captions from ToolCatalog (so renames carry over), and what this PC remembers.</summary>
        internal static JObject Start()
        {
            var lists = new JObject();
            try
            {
                var state = JObject.FromObject(ToolPanels.Find("fills")?.Handle("state", new JObject()) ?? new object());
                lists["granites"] = new JArray((state["granites"] as JArray ?? new JArray()).Select(g => new JObject
                {
                    ["key"] = g["key"], ["name"] = g["name"], ["thumb"] = g["thumb"], ["color"] = g["color"],
                    // the granite search also matches tags; the item title shows the slab size
                    ["size"] = g["size"], ["tags"] = g["tags"],
                }));
                // the color groups, each with its dot (a built-in group's from FillsColors.FamilyDots)
                lists["colors"] = new JArray((state["colors"] as JArray ?? new JArray()).Select(c =>
                {
                    var o = (JObject)c.DeepClone();
                    if (string.IsNullOrEmpty((string)o["dot"]) && FillsColors.FamilyDots.TryGetValue((string)o["id"] ?? "", out var dot)) o["dot"] = dot;
                    return o;
                }));
                lists["favorites"] = state["favorites"] ?? new JArray();
                // the finish tiles as the page reads them: {key (Polish, Frost...), word (Polished, Steeled...), hex, img}
                lists["finishes"] = new JArray((state["finishes"] as JArray ?? new JArray()).Select(f => new JObject
                {
                    ["key"] = f["id"], ["word"] = f["name"], ["hex"] = f["hex"], ["img"] = f["img"], ["help"] = f["help"],
                }));
                // the paints: "No paint" first, then the shop's paints by name
                var paints = new JArray { new JObject { ["key"] = "", ["label"] = "No paint" } };
                foreach (var p in state["paints"] as JArray ?? new JArray())
                    paints.Add(new JObject { ["key"] = p["name"], ["label"] = p["label"] ?? p["name"], ["hex"] = p["hex"], ["css"] = p["css"], ["kind"] = p["kind"] });
                lists["paints"] = paints;
                // emblem plan 9.2 (round 5, 2026-12-09): the shop's emblem paints first (setting emblems.paints)
                lists["emblemPaints"] = JArray.FromObject(EmblemColours.ShopPaints().Select(p => p.Name));
            }
            catch (Exception ex) { Log.Write("window: granite list not read: " + ex.Message); }
            lists["panelStyles"] = JArray.FromObject(WindowContract.PanelStyles.Select(p => p.Label));
            lists["pieceTypes"] = JArray.FromObject(PieceRoles.All.Select(r => new { name = r.Name, thickness = r.Thickness }));
            lists["cuts"] = JArray.FromObject(EngravingTypes.All.Select(c => new
            {
                name = c,
                raised = c == EngravingTypes.RoundRaised || c == EngravingTypes.SquareRaised,
                outline = EngravingTypes.IsOutline(c),
            }));
            try { lists["fontSets"] = JArray.FromObject(LetteringData.FontSets().Select(s => s.Name)); }
            catch { lists["fontSets"] = new JArray(); }
            lists["presets"] = JArray.FromObject(WindowUnits.Presets(WindowSettings.PresetRows(ToolSettings.Text(WindowSettings.PresetsKey)))
                .Select(p => p.Fit ? (object)new { name = p.Name, fit = true } : new { name = p.Name, w = p.W, h = p.H }));
            lists["panelKinds"] = JArray.FromObject(new[] { new { key = PanelUnit.Family, name = "Family" }, new { key = PanelUnit.Names, name = "Names" }, new { key = PanelUnit.Epitaph, name = "Epitaph" } });
            lists["roles"] = JArray.FromObject(WindowCounts.Roles.Select((r, i) => new { key = r, name = WindowCounts.Labels[i] }));
            lists["corners"] = JArray.FromObject(WindowContour.Corners);
            lists["statusWords"] = JObject.FromObject(WindowStatus.Words);
            return new JObject
            {
                ["type"] = "start",
                ["units"] = "in",
                ["lists"] = lists,
                ["captions"] = JObject.FromObject(Captions()),
                ["remember"] = JObject.FromObject(WindowMemory.Start()),
            };
        }

        /// <summary>The captions of the tools the window shows, read from ToolCatalog only (owner: names match the toolbar).
        /// The self-test checks every run id is in the catalog, so the id itself is never shown.</summary>
        internal static Dictionary<string, string> Captions() => ToolCatalog.Captions(WindowAllow.RunIds);

        // ------------------------------------------------------------------ run

        private static object Run(string id, bool shift)
        {
            if (!WindowAllow.IsRun(id)) throw new ToolStop("The DeepCarve window can't run this tool.");
            var caption = Captions().TryGetValue(id, out var c) ? c : id;
            if (id == "lines.contour")
            {
                // Contour: no dialog, the Contour tab's values (remembered on this PC), with Keep the original (owner: version 1)
                double max = ToolCatalog.Setting("lines.bolder")?.Max ?? 0.5;
                var last = ToolSettings.Text(LinesTools.ContourLastKey) == null ? (double?)null : ToolSettings.Number(LinesTools.ContourLastKey, double.NaN);
                var size = WindowContour.StartSize(last, ToolSettings.Number("lines.bolder", 0.015), max);
                var r = WindowQuiet.Contour(ToolKit.Selection(1, "Select the lettering or artwork to contour."), size,
                    ToolSettings.Flag(LinesTools.ContourHolesKey, true), ToolSettings.Text(LinesTools.ContourCornerKey),
                    ToolSettings.Flag(WindowContour.KeepKey, false));
                return new { changed = caption, partial = r.Changed, note = r.Note, message = r.Note };
            }
            if (id == EmblemTools.CompoundId)
            {
                // emblem plan 5.2, round 2 (2026-12-09): the left-out emblems (owner Q4) go in the footer, not a box
                SubscriptionLock.Require();
                var note = EmblemCompound.Compound(out bool cancelled);
                // round 4 (2026-12-09): No to the size question changes nothing; the page says so (WIN.run, r.cancelled)
                if (cancelled) return new { cancelled = true };
                return new { changed = caption, note, message = note };
            }
            if (id == EmblemTools.UncompoundId)
            {
                // review fix, 2026-12-09: run from the window, Uncompound's words go in the footer too (no box from the
                // window). The window's own button sets "emblem.uncompound" with the paint choice; this run takes back
                // each emblem's old paint, the default (owner Q10-1, 2026-12-08)
                SubscriptionLock.Require();
                var note = EmblemCompound.Uncompound(ToolKit.Selection(1, "Select a compounded emblem piece (made with Compound emblems) first."), false, out bool cancelled);
                if (cancelled) return new { cancelled = true };
                return new { changed = caption, note, message = note };
            }
            // tools whose Ctrl opens a "change the number first" dialog run without it; the window has its own boxes
            // a refusal or failure comes back as a ToolStop (the footer says "Can't change"), not a box and then "Done"
            ToolCatalog.RunForWindow(id, new ToolArgs { Ctrl = false, Shift = shift });
            return new { changed = caption };
        }

        // ------------------------------------------------------------------ remember (this PC only)

        private static void Remember(string key, JToken value)
        {
            switch (WindowContract.RememberKey(key))
            {
                case "keep": WindowMemory.Keep = value?.Type == JTokenType.Boolean && (bool)value; break;
                case "anchor":
                    WindowMemory.Anchor = value == null ? WindowUnits.DefaultAnchor : (int)value;
                    WindowWatch.Now();   // X and Y are shown at the anchor: a new view with them at the new one
                    break;
                case "openGroups": WindowMemory.OpenGroups = (value as JArray)?.Select(v => (string)v).ToList(); break;
                case "panelLock": WindowMemory.PanelLock = value?.Type == JTokenType.Boolean && (bool)value; break;
                default:
                    if (key != null && key.StartsWith("tab.", StringComparison.Ordinal)) { WindowMemory.SetTab(key.Substring(4), (string)value); break; }
                    throw new ToolStop("Unknown setting.");
            }
        }

        // ------------------------------------------------------------------ set one field

        private static double Length(JToken v, string what, double min, double max) => Number(v, what, min, max, WindowUnits.Inch);

        private static double Number(JToken v, string what, double min, double max, string unit)
        {
            if (v == null || v.Type == JTokenType.Null) throw new ToolStop("Type " + what + " first.");
            double d;
            if (v.Type == JTokenType.Float || v.Type == JTokenType.Integer) d = (double)v;
            else if (!WindowUnits.TryParse((string)v, unit, out d, out var error)) throw new ToolStop(error);
            var bad = WindowUnits.Check(d, min, max, what, unit);
            if (bad != null) throw new ToolStop(bad);
            return d;
        }

        private static bool Flag(JToken v) => v != null && (v.Type == JTokenType.Boolean ? (bool)v : string.Equals((string)v, "true", StringComparison.OrdinalIgnoreCase) || (string)v == "1" || string.Equals((string)v, "on", StringComparison.OrdinalIgnoreCase));

        private static object Set(string field, JToken value, JObject args)
        {
            if (!WindowAllow.IsSetField(field)) throw new ToolStop("The DeepCarve window can't change this.");
            var label = WindowAllow.Label(field);
            var undo = WindowQuiet.Undo(field);

            // remembered values: no drawing change, no undo step
            if (WindowAllow.RememberOnly.Contains(field)) { SetRemembered(field, value); return new { changed = label, remembered = true }; }

            if (field.StartsWith("page.", StringComparison.Ordinal)) return SetPage(field, value, label, undo);

            var sel = ToolKit.Selection(1, "Select something first.");
            var read = WindowRead.Read();
            // a locked shape or layer was already refused by WindowBridge (SelectionLocked, LockedWords) before this runs

            if (field.StartsWith("size.", StringComparison.Ordinal))
            {
                bool keep = args["keep"]?.Type == JTokenType.Boolean ? (bool)args["keep"] : WindowMemory.Keep;
                int anchor = args["anchor"]?.Type == JTokenType.Integer ? (int)args["anchor"] : WindowMemory.Anchor;
                return SetSize(read, field, value, keep, anchor, label, undo);
            }

            switch (field)
            {
                case "piece.type":
                    {
                        // the page sends the chosen type's thickness from lists.pieceTypes; no number means the type's own
                        var tk = args["thickness"];
                        double? thick = tk != null && (tk.Type == JTokenType.Float || tk.Type == JTokenType.Integer) ? (double?)tk : null;
                        return Done(label, WindowQuiet.SetPieceType(sel, (string)value, thick));
                    }
                case "piece.thickness": return Done(label, WindowQuiet.SetThickness(sel, Length(value, "thickness", 0.01, 240)));
                case "text.fontSet": return Done(label, WindowQuiet.ApplyFontSet(sel, (string)value));
                case "text.cut": return Done(label, WindowQuiet.SetEngravingType(sel, (string)value));
                case "text.role": return Done(label, WindowQuiet.TagRole(sel, (string)value));
                case "text.raisedGranite": return Done(label, WindowQuiet.SetRaisedGranite(sel, Flag(value)));
                case "panel.sectionFinish":
                    {
                        // the finish lock is Unlocked: the finish goes on the picked section of a double outline only
                        var f = FillsFinish.Parse((string)value);
                        if (f == null || !FillsFinish.Picker.Contains(f.Value)) throw new ToolStop("Unknown finish.");
                        return new { changed = FillsFinish.Label(f.Value) + " on the picked section", note = WindowQuiet.PanelFinish(f.Value, false) };
                    }
                case "panel.kind": return Done(label, WindowQuiet.SetPanelKind(sel, string.IsNullOrEmpty((string)value) ? null : (string)value));
                case "panel.rebuild":
                    {
                        // round 6, 2026-12-09 (emblem plan 9.5 / 11.7): the Rebuild block's values rebuild the SELECTED panel, one
                        // undo step "DeepCarve: Rebuild panel"; the shop's saved panel options are not touched (the old Panel
                        // lines fields changed them instead of the panel: the bug noted in plan 9.5)
                        var note = PanelsRebuild.Rebuild(value as JObject, undo, out bool cancelled);
                        if (cancelled) return new { cancelled = true };
                        return new { changed = label, note };
                    }
                case "text.letterSize":
                    {
                        var size = Length(value, "Letter Size", 0.01, 120);
                        var r = TextGeometry.SizeSelection(sel, size, TextGeometry.KeyChar(), false);
                        return new { changed = label, note = r.Message, partial = r.Skipped > 0 ? WindowKinds.Changed(r.Sized, r.Sized + r.Skipped) : "" };
                    }
                case "emblem.uncompound":
                    {
                        // owner Q10-1, 2026-12-08: "Take back its old paint" (old, the default) or "Keep the compounded paint" (keep)
                        var how = ((string)value ?? "old").Trim().ToLowerInvariant();
                        if (how != "old" && how != "keep") throw new ToolStop("Unknown choice.");
                        var note = EmblemCompound.Uncompound(sel, how == "keep", out bool cancelled);
                        // round 4 (2026-12-09): No to the question before it changes nothing; the page says so (WIN.edit, r.cancelled)
                        if (cancelled) return new { cancelled = true };
                        return new { changed = label, note };
                    }
                case "emblem.paint":
                case "emblem.finish":
                case "emblem.refit":
                case "emblem.match":
                    return new { changed = label, note = SetEmblem(sel, field, (string)value, undo) };
                case "lines.nodeType":
                case "lines.segment":
                case "lines.join":
                case "lines.break":
                    return new { changed = WindowQuiet.Nodes(sel, field == "lines.join" ? "join" : field == "lines.break" ? "break" : (string)value) };
            }

            if (field.StartsWith("text.", StringComparison.Ordinal)) return SetText(sel, field, value, label, undo, args);
            if (field.StartsWith("lines.", StringComparison.Ordinal)) return SetStroke(sel, field, value, label, undo);
            throw new ToolStop("The DeepCarve window can't change this.");
        }

        /// <summary>
        /// The Emblem tab's paint and finish fields (emblem plan 9.9 and 11.6; round 5, 2026-12-09), each ONE undo step
        /// "DeepCarve: &lt;label&gt;". Paint: the whole emblem's lines (owner, 2026-12-08: no break-apart); a compounded
        /// piece's made parts and its one paint. Finish inside: the stone's own granite, only the finish picked (owner,
        /// revision 4). Returns the note for the footer, or null.
        /// </summary>
        private static string SetEmblem(ShapeRange sel, string field, string value, string undo)
        {
            var members = ToolKit.Look(d => Emblems.Members(sel));
            var sets = new List<Shape>();
            foreach (Shape s in sel) if (Emblems.IsTopLevel(s) && Emblems.IsSet(s)) sets.Add(s);
            if (members.Count == 0 && sets.Count == 0) throw new ToolStop("Select an emblem or a panel.");
            var all = members.Select(m => m).ToList();
            foreach (var s in sets) all.Add(new List<Shape> { s });
            var tops = new List<Shape>();
            string note = null;
            switch (field)
            {
                case "emblem.paint":
                    {
                        var name = (value ?? "").Trim();
                        PaintColor p = null;
                        if (name.Length > 0) { p = FillsPaints.Find(name); if (p == null) throw new ToolStop("\"" + name + "\" is not a paint."); }
                        int n = 0;
                        bool regrouped = false;
                        ToolKit.Run(undo, d =>
                        {
                            foreach (var m in all)
                                foreach (var s in m)
                                {
                                    if (!LinesGeometry.Alive(s)) continue;
                                    if (ToolKit.IsLockedOrLayer(s)) { tops.Add(s); continue; }
                                    n += EmblemColours.Paint(s, p, out var newTop);
                                    // review, 2026-12-09: leaf paint groups a single-shape emblem with its overlays; the
                                    // group is selected again, so the window and the next tool act on the emblem
                                    try { if (newTop != null && newTop.StaticID != s.StaticID) regrouped = true; } catch { }
                                    tops.Add(newTop ?? s);
                                }
                        });
                        if (regrouped) { try { LinesGeometry.Range(tops).CreateSelection(); } catch { } }
                        if (p != null) ToolSettings.SetText(EmblemColours.LastKey, p.Name);
                        if (n == 0) throw new ToolStop(p == null ? "Nothing in the selection is painted." : "Nothing in the selection has a line to paint.");
                        if (sets.Count > 0 && members.Count == 0)
                            note = p == null ? "The piece has no paint now." : "One paint for the piece: " + p.Name + ". Uncompound can keep it or take back each emblem's old paint.";
                        break;
                    }
                case "emblem.finish":
                case "emblem.refit":
                    {
                        GraniteFinish? f = null;
                        bool refit = field == "emblem.refit";
                        if (!refit && !string.IsNullOrWhiteSpace(value))
                        {
                            f = FillsFinish.Parse(value);
                            if (f == null || !FillsFinish.Picker.Contains(f.Value)) throw new ToolStop("Unknown finish.");
                        }
                        EmblemColours.FinishResult r = null;
                        ToolKit.Run(undo, d =>
                        {
                            if (!refit) { r = EmblemColours.SetFinish(all, f, false, tops); return; }
                            // Refit: each emblem keeps its own finish; its granite shape is made again from its outline
                            r = new EmblemColours.FinishResult();
                            foreach (var m in all)
                            {
                                var g = m.Select(EmblemColours.GraniteOf).FirstOrDefault(x => x != null);
                                var keep = g == null ? null : FillsGranite.ReadTag(g)?.FinishValue;
                                if (keep == null) continue;
                                var one = EmblemColours.SetFinish(new List<List<Shape>> { m }, keep, true, tops);
                                r.Done += one.Done; r.NoStone += one.NoStone; r.NoPicture += one.NoPicture; r.Locked += one.Locked;
                                if (one.Missing != null) r.Missing = one.Missing;
                            }
                        });
                        note = FinishWords(r, f == null && !refit);
                        try { if (tops.Count > 0) LinesGeometry.Range(tops).CreateSelection(); } catch { }
                        break;
                    }
                case "emblem.match":
                    {
                        int n = 0;
                        ToolKit.Run(undo, d => { n = EmblemColours.MatchStone(all); });
                        if (n == 0) throw new ToolStop("The granite inside already is the stone's.");
                        note = "The granite inside now matches the stone.";
                        break;
                    }
            }
            return note;
        }

        private static string FinishWords(EmblemColours.FinishResult r, bool removing)
        {
            if (r == null) return null;
            if (removing)
            {
                if (r.Removed == 0) throw new ToolStop("There is no granite inside to take off.");
                return null;
            }
            var bits = new List<string>();
            if (r.NoStone > 0) bits.Add("No stone under " + (r.NoStone == 1 ? "this emblem" : r.NoStone + " emblems") + ": put it on a granite piece first.");
            if (r.NoPicture > 0) bits.Add("The stone's granite has no picture for " + (r.Missing ?? "that finish") + ", so nothing was put on " + (r.NoPicture == 1 ? "one emblem." : r.NoPicture + " emblems."));
            if (r.SetNone > 0) bits.Add("A compounded piece gets its granite inside from its emblems: uncompound it, give the emblems a finish inside, and compound them again.");
            if (r.Locked > 0) bits.Add(r.Locked + " locked, left as they were.");
            if (r.Done == 0) throw new ToolStop(bits.Count > 0 ? string.Join(" ", bits) : "Nothing in the selection can take a finish inside.");
            return bits.Count == 0 ? null : string.Join(" ", bits);
        }

        private static void SetRemembered(string field, JToken value)
        {
            switch (field)
            {
                case "text.gapAcross": ToolSettings.RememberNumber(PanelsSpacing.AcrossKey, Length(value, "gap", 0, 100)); break;
                case "text.gapDown": ToolSettings.RememberNumber(PanelsSpacing.DownKey, Length(value, "gap", 0, 100)); break;
                case "panel.marginEnds":
                case "panel.marginTopBottom":
                    {
                        // shop-wide, as on the Settings docker (D9): the kind of the selected panel picks the setting
                        string kind = null;
                        try { var read = WindowRead.Read(); var p = WindowRead.PanelShape(read); if (p != null) kind = PanelsModel.UnitOf(p, PanelsModel.UnitsNear(p))?.Kind; } catch { }
                        var keys = WindowPanelMargins.Keys(kind);
                        var key = field == "panel.marginEnds" ? keys.Ends : keys.Top;
                        var def = ToolCatalog.Setting(key);
                        ToolSettings.SetNumber(key, Number(value, "margin", def?.Min ?? 0, def?.Max ?? 24, keys.Unit == "xLetter" ? WindowUnits.Plain : WindowUnits.Inch));
                        break;
                    }
                case "piece.snap": if (Flag(value) != Pieces.On(Pieces.SnapKey)) Pieces.ToggleSnap(); break;
                case "contour.size":
                    {
                        double max = ToolCatalog.Setting("lines.bolder")?.Max ?? 0.5;
                        var size = Length(value, "contour size", -max, max);
                        var bad = WindowContour.CheckSize(size, max);
                        if (bad != null) throw new ToolStop(bad);
                        ToolSettings.RememberNumber(LinesTools.ContourLastKey, size);
                        break;
                    }
                case "lines.tolerance":
                    {
                        // the shop's Extra node allowance (the same setting Ctrl + Remove extra nodes changes)
                        var def = ToolCatalog.Setting("lines.reduce");
                        ToolSettings.SetNumber("lines.reduce", Length(value, "allowance", def?.Min ?? 0.0001, def?.Max ?? 0.1));
                        break;
                    }
                case "contour.holes": ToolSettings.RememberFlag(LinesTools.ContourHolesKey, Flag(value)); break;
                case "contour.corner": ToolSettings.RememberText(LinesTools.ContourCornerKey, WindowContour.Corner((string)value)); break;
                case "contour.keep": ToolSettings.RememberFlag(WindowContour.KeepKey, Flag(value)); break;
            }
        }

        // ------------------------------------------------------------------ page (nothing selected)

        private static object SetPage(string field, JToken value, string label, string undo)
        {
            if (ToolKit.App?.ActiveDocument == null) throw new ToolStop("Open or start a drawing first.");
            if (field == "page.fit") { ArrangePages.FitToArtwork(); return new { changed = label }; }
            if (field == "page.preset")
            {
                var name = (string)value;
                var presets = WindowUnits.Presets(WindowSettings.PresetRows(ToolSettings.Text(WindowSettings.PresetsKey)));
                var p = presets.FirstOrDefault(x => x.Name.Equals(name ?? "", StringComparison.OrdinalIgnoreCase)) ?? throw new ToolStop("Pick a page size from the list.");
                if (p.Fit) { ArrangePages.FitToArtwork(); return new { changed = "Fit page to artwork" }; }
                ToolKit.Run(undo, d => d.ActivePage.SetSize(p.W, p.H), fast: false);
                return new { changed = label };
            }
            if (field == "page.orient")
            {
                bool land = string.Equals((string)value, "landscape", StringComparison.OrdinalIgnoreCase);
                ToolKit.Run(undo, d => d.ActivePage.Orientation = land ? cdrPageOrientation.cdrLandscape : cdrPageOrientation.cdrPortrait, fast: false);
                return new { changed = label };
            }
            var v = Length(value, field == "page.w" ? "page width" : "page height", 0.1, 500);
            ToolKit.Run(undo, d =>
            {
                var page = d.ActivePage;
                if (field == "page.w") page.SetSize(v, page.SizeHeight); else page.SetSize(page.SizeWidth, v);
            }, fast: false);
            return new { changed = label };
        }

        // ------------------------------------------------------------------ size and position

        private static object SetSize(WindowSelection read, string field, JToken value, bool keep, int anchor, string label, string undo)
        {
            bool panel = read.Kind == WindowKinds.Panel;
            // panels keep their line width, pieces their snap and joints (4.6); emblems with a panel too (review 2026-12-09)
            bool slow = panel || read.Kind == WindowKinds.Piece || (read.Kind == WindowKinds.Emblem && read.Facts.Any(f => f.Panel));
            if (panel) anchor = 4;
            var range = read.Range;
            // the typed value is checked before the undo step starts, so a typing mistake never leaves an empty step
            double typed = 0;
            switch (field)
            {
                case "size.w": typed = Length(value, "width", 0.001, 500); break;
                case "size.h": typed = Length(value, "height", 0.001, 500); break;
                case "size.x": typed = Length(value, "X", -10000, 10000); break;
                case "size.y": typed = Length(value, "Y", -10000, 10000); break;
                case "size.rot": typed = Number(value, "angle", -360, 360, WindowUnits.Degree); break;
            }
            if (field == "size.w" || field == "size.h")
            {
                // the new size is worked out before the undo step too: a refusal never leaves an empty step
                ToolKit.Look(d =>
                {
                    range.GetBoundingBox(out _, out _, out double w0, out double h0, false);
                    var s0 = WindowUnits.Keep(w0, h0, field == "size.w" ? typed : (double?)null, field == "size.h" ? typed : (double?)null, keep);
                    if (s0.W <= 0 || s0.H <= 0) throw new ToolStop("The size must be above 0.");
                    return 0;
                });
            }
            ToolKit.Run(undo, d =>
            {
                range.GetBoundingBox(out double x, out double y, out double w, out double h, false);
                var a = WindowUnits.AnchorOf(anchor, x, y, w, h);
                switch (field)
                {
                    case "size.w":
                    case "size.h":
                        {
                            double? nw = null, nh = null;
                            if (field == "size.w") nw = typed; else nh = typed;
                            var size = WindowUnits.Keep(w, h, nw, nh, keep);
                            if (size.W <= 0 || size.H <= 0) throw new ToolStop("The size must be above 0.");
                            if (w < 1e-6 || h < 1e-6)
                            {
                                // a straight line has no height (or width): only its length changes
                                range.SetSizeEx(a.X, a.Y, w < 1e-6 ? w : size.W, h < 1e-6 ? h : size.H);
                            }
                            else range.SetSizeEx(a.X, a.Y, size.W, size.H);
                            break;
                        }
                    case "size.x":
                    case "size.y":
                        {
                            double nx = field == "size.x" ? typed : a.X;
                            double ny = field == "size.y" ? typed : a.Y;
                            range.SetPositionEx(WindowUnits.ToRef(anchor, panel), nx, ny);
                            break;
                        }
                    case "size.rot":
                        {
                            double angle = typed;
                            double now = 0;
                            if (range.Count == 1) { try { now = range[1].RotationAngle; } catch { } }
                            double by = range.Count == 1 ? angle - now : angle;   // several shapes: the angle typed turns them by that much
                            if (Math.Abs(by) > 1e-9) range.RotateEx(by, a.X, a.Y);
                            break;
                        }
                    case "size.flipH": range.Flip(cdrFlipAxes.cdrFlipHorizontal); break;
                    case "size.flipV": range.Flip(cdrFlipAxes.cdrFlipVertical); break;
                }
            }, fast: !slow);
            return new { changed = label };
        }

        // ------------------------------------------------------------------ text (CorelDRAW properties)

        private static object SetText(ShapeRange sel, string field, JToken value, string label, string undo, JObject args)
        {
            var texts = new List<Shape>();
            foreach (Shape s in sel) { try { texts.AddRange(ToolKit.Leaves(s).Where(ToolKit.IsText)); } catch { } }
            if (texts.Count == 0) throw new ToolStop("There is no text in the selection (lettering in curves has no font).");
            int done = 0, skipped = 0, failed = 0;
            // checked before the undo step starts, so a typing mistake never leaves an empty step
            cdrFontStyle style = cdrFontStyle.cdrNormalFontStyle;
            cdrFontStyle? fontStyle = null;
            double num = 0;
            cdrAlignment align = cdrAlignment.cdrLeftAlignment;
            switch (field)
            {
                case "text.font":
                    if (string.IsNullOrWhiteSpace((string)value)) throw new ToolStop("Pick a font.");
                    // the page may send the style to use with the new font (the old one when the font has it)
                    fontStyle = args?["style"]?.Type == JTokenType.String && WindowUnits.TryStyle((string)args["style"], out var fs) ? fs : (cdrFontStyle?)null;
                    break;
                case "text.style": if (!WindowUnits.TryStyle((string)value, out style)) throw new ToolStop("CorelDRAW has no style called \"" + value + "\"."); break;
                case "text.widthPct": num = Number(value, "width", 10, 400, WindowUnits.Percent); break;
                case "text.slant": num = Number(value, "slant", -60, 60, WindowUnits.Degree); break;
                case "text.charSpacing": num = Number(value, "letter space", -100, 2000, WindowUnits.Percent); break;
                case "text.lineSpacing": num = Number(value, "line spacing", 0, 2000, WindowUnits.Percent); break;
                case "text.baseline": num = Number(value, "baseline shift", -1000, 1000, WindowUnits.Percent); break;
                case "text.kerning": num = Number(value, "kerning", -1000, 1000, WindowUnits.Percent); break;
                case "text.align":
                    switch ((string)value)
                    {
                        case "left": align = cdrAlignment.cdrLeftAlignment; break;
                        case "center": align = cdrAlignment.cdrCenterAlignment; break;
                        case "right": align = cdrAlignment.cdrRightAlignment; break;
                        case "full": align = cdrAlignment.cdrFullJustifyAlignment; break;
                        case "force": align = cdrAlignment.cdrForceJustifyAlignment; break;
                        case "none": align = cdrAlignment.cdrNoAlignment; break;
                        default: throw new ToolStop("Pick Left, Center, Right, Full justify or Force justify.");
                    }
                    break;
            }
            // refusals that need no change are made before the undo step starts, so they never leave an empty step
            if (texts.All(ToolKit.IsLocked)) throw new ToolStop("The selected text is locked.");
            if (field == "text.kerning")
            {
                foreach (var t in texts)
                {
                    if (ToolKit.IsLocked(t)) continue;
                    TextRange picked = null;
                    try { picked = t.Text.Selection; } catch { }
                    if (picked == null || picked.Length != 2) throw new ToolStop("Pick two letters with the Text tool to kern them.");
                }
            }
            ToolKit.Run(undo, d =>
            {
                foreach (var t in texts)
                {
                    bool locked = false;
                    try { locked = t.Locked; } catch { }
                    if (locked) { skipped++; continue; }
                    try
                    {
                        var story = t.Text.Story;
                        switch (field)
                        {
                            case "text.font":
                                story.Font = (string)value;
                                if (fontStyle.HasValue) { try { story.Style = fontStyle.Value; } catch { } }
                                break;
                            case "text.style": story.Style = style; break;
                            case "text.charSpacing": story.CharSpacing = (float)num; break;
                            case "text.lineSpacing": story.LineSpacing = (float)num; break;
                            case "text.baseline": story.VertShift = (int)Math.Round(num); break;
                            case "text.align": story.Alignment = align; break;
                            case "text.kerning":
                                {
                                    var picked = t.Text.Selection;
                                    if (picked == null || picked.Length != 2) throw new ToolStop("Pick two letters with the Text tool to kern them.");
                                    picked.RangeKerning = (int)Math.Round(num);
                                    break;
                                }
                            case "text.widthPct":
                                {
                                    t.GetMatrix(out double d11, out double d12, out double d21, out double d22, out _, out _);
                                    var now = WindowUnits.WidthAndSlant(d11, d12, d21, d22).WidthPct;
                                    if (now > 0.1 && Math.Abs(now - num) > 0.05) t.StretchEx(t.CenterX, t.CenterY, num / now, 1, true);
                                    break;
                                }
                            case "text.slant":
                                {
                                    t.GetMatrix(out double d11, out double d12, out double d21, out double d22, out _, out _);
                                    var now = WindowUnits.WidthAndSlant(d11, d12, d21, d22).Slant;
                                    if (Math.Abs(now - num) > 0.05) t.SkewEx(num - now, 0, t.CenterX, t.CenterY);
                                    break;
                                }
                        }
                        done++;
                    }
                    catch (ToolStop) { throw; }
                    catch (Exception ex) { skipped++; failed++; Log.Write("window: " + field + " not set on a text: " + ex.Message); }
                }
            });
            // a text CorelDRAW would not change is not called locked
            if (done == 0) throw new ToolStop(failed > 0 ? "CorelDRAW did not change the selected text." : skipped > 0 ? "The selected text is locked." : "Nothing was changed.");
            return new { changed = label, partial = WindowKinds.Changed(done, done + skipped) };
        }

        // ------------------------------------------------------------------ stroke

        private static object SetStroke(ShapeRange sel, string field, JToken value, string label, string undo)
        {
            double width = 0;
            int r = 0, g = 0, b = 0;
            if (field == "lines.strokeWidth") width = Length(value, "stroke width", 0, 4);
            else if (field == "lines.strokeColor")
            {
                var hex = ((string)value ?? "").Trim().TrimStart('#');
                if (hex.Length == 3) hex = new string(new[] { hex[0], hex[0], hex[1], hex[1], hex[2], hex[2] });
                if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                    throw new ToolStop("Type the color as #RRGGBB, for example #1d1d1f.");
                r = (rgb >> 16) & 255; g = (rgb >> 8) & 255; b = rgb & 255;
            }
            else throw new ToolStop("The DeepCarve window can't change this.");
            int done = 0, total = 0;
            ToolKit.Run(undo, d =>
            {
                foreach (var s in LinesGeometry.Leaves(sel))
                {
                    total++;
                    try
                    {
                        if (s.Locked || LinesGeometry.IsBitmap(s) || !s.CanHaveOutline) continue;
                        if (field == "lines.strokeWidth")
                        {
                            if (width <= 0) s.Outline.SetNoOutline();
                            else s.Outline.Width = width;
                        }
                        else
                        {
                            var c = new Color();
                            c.RGBAssign(r, g, b);
                            if (s.Outline.Type == cdrOutlineType.cdrNoOutline) s.Outline.SetProperties(ToolSettings.Number("lines.width", 0.01), Color: c);
                            else s.Outline.Color = c;
                        }
                        done++;
                    }
                    catch (Exception ex) { Log.Write("window: stroke not set: " + ex.Message); }
                }
            });
            if (done == 0) throw new ToolStop("None of the selected shapes can take a stroke.");
            return new { changed = label, partial = WindowKinds.Changed(done, total) };
        }
    }
}
