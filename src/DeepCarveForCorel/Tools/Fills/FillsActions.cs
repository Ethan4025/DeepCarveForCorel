using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The granite actions the toolbar and the Granite panel share. Each asks its questions first, then
    /// changes the drawing as one undo step, and returns a short line for the user (null when cancelled).
    /// </summary>
    internal static class FillsActions
    {
        // switches on the panel's Settings (all on unless the user turns them off)
        public const string AskEmpty = "fills.ask-empty";
        public const string AskGrayOnSave = "fills.ask-grey-on-save";
        public const string RestoreAfterSave = "fills.restore-after-save";
        public const string AskRestoreOnOpen = "fills.ask-restore-on-open";
        public const string WarnForget = "fills.warn-forget";
        /// <summary>The granite used last (its library key).</summary>
        public const string LastKey = "fills.last";

        public static readonly string[] Switches = { AskEmpty, AskGrayOnSave, RestoreAfterSave, AskRestoreOnOpen, WarnForget };

        public static bool On(string key) => ToolSettings.Switch(key, true);

        /// <summary>Said when a granite click leaves emblems out (emblem plan 9.4; owner, revision 4, 2026-12-08).</summary>
        internal const string EmblemWords = "Emblems take the granite of the stone they are on: change the stone, or the finish in the DeepCarve window.";

        /// <summary>
        /// Puts a granite on the selection (every granite click: Granite tab tile, favorites, library, Apply, the Granite
        /// drop-down): granite shapes take it in their finish as before (locked ones too, like the whole page). When the
        /// selection holds no stone part yet (no finish shade, no granite picture: an imported face, color artwork),
        /// every other selected shape that takes a fill (also inside groups) becomes a granite piece in its own finish,
        /// Polished when it has none (owner's report 2026-12-05, <see cref="FillsGranite.MakeGranite"/>). A selection that
        /// holds a stone part is a granite swap: the rest is left alone, as before. Never turned into granite: paint or
        /// leaf, finish swatches, see-through shapes, black cut lettering, locked shapes (<see cref="FillsGranite.KeepsOwn"/>).
        /// Nothing selected (after asking when that switch is on): every granite shape of the page. <paramref name="problems"/> is true when the line should be shown
        /// even from the toolbar (finishes missing, shapes refused).
        /// </summary>
        public static string Apply(string key, out bool problems)
        {
            problems = false;
            var g = FillsLibrary.Find(key);
            if (g == null) { FillsLibrary.All(true); g = FillsLibrary.Find(key); }
            if (g == null) throw new ToolStop("That granite is no longer in the library. Pick another one in the Granite panel.");
            var sel = ToolKit.Selection(0);
            bool page = sel == null || sel.Count == 0;
            if (page && On(AskEmpty) && !ToolDialogs.Confirm("Granite", "Nothing is selected. Put " + g.Name + " on every granite shape on this page?", "Whole page", "Cancel"))
                return null;
            ToolSettings.SetText(LastKey, g.Key);

            int kept = 0, notGranite = 0, followed = 0, emblemsLeft = 0;
            var r = ToolKit.Run("Granite: " + g.Name, d =>
            {
                if (page)
                {
                    // the whole page: only what already is granite (finish grays, lettering, granite pictures)
                    var all = FillsGranite.PageShapes(d.ActivePage);
                    var unlocked = FillsGranite.UnlockAll(all);
                    try
                    {
                        // emblem plan 9.4 (round 5, 2026-12-09): emblem granite follows its stone, never the click itself
                        var res = FillsGranite.Apply(FillsGranite.Parts(all).Where(x => !EmblemColours.OwnGranite(x)).ToList(), g);
                        followed = EmblemColours.FollowStones(d.ActivePage);
                        if (res.Done > 0) ToolKit.SetDocTag(d, FillsGranite.TagName, "Yes");
                        return res;
                    }
                    finally { FillsGranite.Relock(unlocked); }
                }
                var top = FillsSpecial.TopLevel(sel);
                // owner, revision 4 (2026-12-08): an emblem takes the granite of the stone it is on, so a granite click
                // leaves selected emblems and compounded pieces out (round 5, 2026-12-09)
                emblemsLeft = top.Count(s => Emblems.IsSet(s) || (Emblems.IsEmblem(s) && !Emblems.IsBuiltPanel(s)));
                if (emblemsLeft > 0) top = top.Where(s => !(Emblems.IsSet(s) || (Emblems.IsEmblem(s) && !Emblems.IsBuiltPanel(s)))).ToList();
                // what a granite click may turn into granite: the unlocked fillable parts of the selection (also inside
                // groups) that are not granite yet, read before anything is unlocked. Never: paint or leaf, finish swatches,
                // see-through shapes (highlights, shadows), shapes with no fill (outlines, margin guides), locked shapes.
                var open = FillsGranite.PickerParts(top, out int locked);
                var rest = new List<Shape>();
                foreach (var s in open)
                {
                    bool takes;
                    try { takes = FillsGranite.TakesGranite(s); } catch { takes = true; }
                    if (takes) continue;
                    string why = null;
                    try { why = FillsGranite.KeepsOwn(s); } catch { why = "unreadable"; }
                    if (why != null) { kept++; continue; }
                    rest.Add(s);
                }
                // the granite shapes take this granite as before, locked ones too (unlocked and locked again, like the
                // whole page, grayscale and Bring back)
                var opened = FillsGranite.UnlockAll(top);
                try
                {
                    var granite = new List<Shape>();
                    bool stone = false;
                    foreach (var s in FillsGranite.Parts(top))
                    {
                        bool takes;
                        try { takes = FillsGranite.TakesGranite(s); } catch { takes = true; }
                        if (!takes || EmblemColours.OwnGranite(s)) continue;
                        granite.Add(s);
                        try { if (!stone && FillsGranite.IsStonePart(s)) stone = true; } catch { }
                    }
                    var done = FillsGranite.Apply(granite, g);
                    if (stone) followed = EmblemColours.FollowStones(d.ActivePage);
                    done.Skipped += kept;
                    if (stone)
                    {
                        // a selection that holds a stone part is a granite swap: artwork, an emblem or colored text in it
                        // is left alone, as before (selecting a shape by itself turns it into granite)
                        notGranite = rest.Count;
                        done.Skipped += rest.Count;
                    }
                    else
                    {
                        // nothing selected is a stone part yet (an imported face, color artwork): it becomes granite pieces,
                        // each in its own finish, the way the finish picker makes them
                        var made = FillsGranite.MakeGranite(rest, g);
                        done.Done += made.Done;
                        done.Converted = made.Converted;
                        done.Failed += made.Failed;
                        done.Locked = locked;
                        // made granite but no picture for its finish: it has the finish's shade now, the granite goes on later
                        foreach (var m in made.Missing) for (int i = 0; i < m.Value; i++) done.Miss(m.Key + " (given its finish shade instead)");
                    }
                    if (done.Done > 0 || done.Missing.Count > 0) FillsGranite.MarkDoc(d);
                    return done;
                }
                finally { FillsGranite.Relock(opened); }
            });
            Log.Write("tools: granite " + g.Key + " on " + r.Done + " shapes, " + r.Converted + " turned into granite, " + r.Skipped + " skipped (" +
                      kept + " painted, finish swatch or see-through), " + r.Locked + " locked, " + r.Missing.Values.Sum() + " missing finish");
            if (r.Done == 0 && r.Missing.Count == 0 && r.Failed == 0 && emblemsLeft > 0 && followed == 0)
                throw new ToolStop(EmblemWords);
            if (r.Done == 0 && r.Missing.Count == 0 && r.Failed == 0)
            {
                if (page)
                    throw new ToolStop("Nothing on this page is in a finish shade. Granite goes on the finish shades (Steeled, Dusted, Rock Pitch, Polished, Sawn, Starburst); black lettering (K100) and white (K0) stay as they are. Select a shape to turn it into granite.");
                if (r.Locked > 0) throw new ToolStop("The selected shapes are locked. Unlock them first.");
                if (kept > 0) throw new ToolStop("Painted shapes, finish swatches and see-through shapes keep their look with a granite click. Use a finish (Finishes & colors tab) to turn them into granite.");
                throw new ToolStop("Nothing selected can take granite (shapes with no fill, like outlines, stay as they are).");
            }
            problems = r.Missing.Count > 0 || r.Failed > 0 || r.Locked > 0;
            var line = r.Done > 0 ? g.Name + " on " + Shapes(r.Done) + (r.Converted > 0 ? " (" + r.Converted + " turned into granite " + (r.Converted == 1 ? "piece" : "pieces") + ")" : "") + "." : "";
            if (r.Skipped > 0 && r.Done > 0)
                line += " " + Shapes(r.Skipped) + " left alone (not granite" + (notGranite > 0 ? "; select one by itself and click a granite to turn it into granite" : "") + ").";
            var said = Join(line, r, "left as they were");
            if (r.Locked > 0) said += (said.Length > 0 ? "\n" : "") + Shapes(r.Locked) + " locked, left as they were.";
            if (followed > 0) said += (said.Length > 0 ? " " : "") + "The granite inside " + (followed == 1 ? "1 emblem" : followed + " emblems") + " on it follows the stone.";
            if (emblemsLeft > 0) said += (said.Length > 0 ? "\n" : "") + EmblemWords;
            return said;
        }

        /// <summary>Registered on/off setting (Granite, default on): ask before the finish picker turns black cut lettering (K100) into a finish.</summary>
        public const string AskCutFinish = "fills.ask-cut-finish";

        /// <summary>
        /// The finish picker (the Granite and Finishes & colors tab swatches): gives EVERY selected
        /// shape (also inside groups) this finish as one undo step, granite or not: color artwork, black and white shapes,
        /// other pictures, painted lettering, text. Each gets its own granite (or the granite to apply, picked in the Granite
        /// tab) in that finish and is tagged as granite; with no granite picked, or no picture for the finish, it gets the
        /// finish's gray and the granite goes on when one is applied (see <see cref="FillsGranite.SetFinish"/>). Before black
        /// cut lettering (K100) changes it asks once (setting <see cref="AskCutFinish"/>, "Don't ask me again" turns it off);
        /// No keeps the cut letters and still changes the rest. Locked shapes are skipped and counted.
        /// Null when cancelled.
        /// </summary>
        public static string SetFinish(GraniteFinish f, out bool problems)
        {
            problems = false;
            var label = FillsFinish.Label(f);
            var sel = ToolKit.Selection(1, "Select the shapes or lettering that get the " + label.ToLowerInvariant() + " finish first.");
            var top = FillsSpecial.TopLevel(sel);
            if (top.Count == 0) throw new ToolStop("Select the shapes or lettering that get the " + label.ToLowerInvariant() + " finish first (the proof info bar can't take a finish).");
            var key = ToolSettings.Text(LastKey);
            var pick = FillsLibrary.Find(key);
            if (pick == null && key != null) { FillsLibrary.All(true); pick = FillsLibrary.Find(key); }

            // black cut lettering would become raised letters: ask first (once per click)
            bool cutToo = true;
            int cut = ToolKit.Look(d => FillsGranite.PickerParts(top, out _).Count(FillsGranite.ShowsCut));
            if (cut > 0 && ToolSettings.Switch(AskCutFinish, true))
            {
                var question = cut == 1
                    ? "Change 1 cut letter to " + label + "? It will be raised (not cut)."
                    : "Change " + cut + " cut letters to " + label + "? They will be raised (not cut).";
                var answer = ToolDialogs.ConfirmDontAsk(label, question, out bool dontAsk);
                if (answer == null) return null;
                cutToo = answer.Value;
                if (dontAsk)
                {
                    // shop-wide (a registered setting): Settings > Granite turns the question back on
                    ToolSettings.SetSwitch(AskCutFinish, false);
                    Log.Write("tools: finish picker will no longer ask before changing cut lettering");
                }
            }

            var r = ToolKit.Run("Finish: " + label, d =>
            {
                var parts = FillsGranite.PickerParts(top, out int locked);
                var res = FillsGranite.SetFinish(parts, f, pick, cutToo, locked);
                FillsGranite.MarkDoc(d);
                EngravingByColor.Apply(top);                  // the shop's color table: the cut type of this finish gray
                return res;
            });
            int pending = r.Missing.Values.Sum();
            Log.Write("tools: finish " + f + " (" + (pick?.Key ?? "no granite picked") + ") on " + r.Done + " shapes, " + pending + " gray waiting for a granite, " +
                      r.Kept + " cut letters kept, " + r.Locked + " locked");
            if (r.Done == 0 && pending == 0 && r.Failed == 0 && r.Kept == 0)
                throw new ToolStop(r.Locked > 0 ? "The selected shapes are locked. Unlock them first." : "Nothing selected can take a finish.");
            problems = r.Missing.Count > 0 || r.Failed > 0 || r.Locked > 0;
            var notes = new List<string>();
            if (r.Done > 0) notes.Add(label + " on " + Shapes(r.Done) + ".");
            if (r.Missing.Count > 0) notes.Add(r.MissingText("given the " + FillsFinish.ShadeWords(f) + "; the granite goes on when you apply one" +
                                                              (r.Missing.ContainsKey(FillsGranite.NoGranitePicked) ? " (pick it in the Granite tab)" : "")));
            if (r.Kept > 0) notes.Add((r.Kept == 1 ? "1 cut letter" : r.Kept + " cut letters") + " left as they were.");
            if (r.Locked > 0) notes.Add(Shapes(r.Locked) + " locked, left as they were.");
            if (r.Failed > 0) notes.Add(Shapes(r.Failed) + " could not be changed (details in the log).");
            return string.Join("\n", notes);
        }

        /// <summary>The granite and finish of the one selected shape, e.g. "Bahama Blue — Polished".</summary>
        public static string Which()
        {
            var sel = ToolKit.Selection(1, "Select one shape first.");
            if (sel.Count != 1) throw new ToolStop("Select just one shape.");
            return ToolKit.Look(d => Describe(sel[1]));
        }

        private static string Describe(Shape shape)
        {
            var parts = FillsGranite.Parts(new[] { shape });
            // paint or leaf (the Paint tool, the Paint colors, or a paint color put on by hand)
            var owner = FillsPaints.PaintOwner(shape);
            var paint = owner == null ? null : FillsPaints.ShownPaint(shape);
            var painted = paint != null ? "Painted: " + paint.Label : owner != null ? "Painted" : null;
            foreach (var s in parts)
            {
                var tag = FillsGranite.ReadTag(s);
                var f = tag?.FinishValue;
                if (f == null) continue;
                var gray = FillsGranite.NeedsRestore(s, tag) ? " (shown in its finish shade now)" : "";
                if (FillsFinish.IsPlain(f.Value))
                {
                    // lettering (K100) or white (K0) that remembers a granite: the paint it shows or remembers, if any
                    var kept = FillsPaints.Find(tag.Paint) ?? FillsOldStains.PaintFor(tag.Stain);
                    if (painted == null && kept != null && FillsGranite.NeedsRestore(s, tag))
                        return (tag.Name != null ? tag.Name + " — " : "") + FillsFinish.Words(f.Value) + ", gray now: " + kept.Label + " comes back with the granite";
                    return (tag.Name != null ? tag.Name + " — " : "") + (painted ?? FillsFinish.Words(f.Value) + ", K" + tag.K);
                }
                // a finish waiting for its granite (the finish picker with no granite picked, or none with that finish)
                if (!FillsGranite.IsGranite(tag)) return FillsFinish.Words(f.Value) + ", no granite yet: it goes on when you apply one.";
                return tag.Name + " — " + FillsFinish.Words(f.Value) + gray;
            }
            if (painted != null) return painted + ".";
            var k = parts.Count == 1 ? ToolKit.GrayK(parts[0]) : -1;
            var gray2 = FillsFinish.FromK(k);
            if (gray2 != null) return "No granite on this shape yet. Its color means " + FillsFinish.Words(gray2.Value) + ".";
            return "This shape has no granite.";
        }

        /// <summary>Grays the granite on every page of the active drawing (lettering black), remembering it on each shape.</summary>
        public static string ToGray()
        {
            var d = ToolKit.Doc;
            var r = FillsGranite.OnDocument(d, "Set Grayscale", parts => { var x = FillsGranite.Gray(parts); FillsGranite.MarkDoc(d); return x; });
            Log.Write("tools: grayscale " + r.Done + " shapes");
            if (r.Done == 0) throw new ToolStop("There is no granite or painted lettering showing in this drawing.");
            return Join("Grayscale: " + Shapes(r.Done) + ". Bring back granite puts the granite and the paint back.", r, "left as they were");
        }

        /// <summary>Brings the remembered granite back on every page of the active drawing.</summary>
        public static string Restore(out bool problems)
        {
            var d = ToolKit.Doc;
            FillsLibrary.All(true);
            var r = FillsGranite.OnDocument(d, "Bring back granite", parts => { var x = FillsGranite.Restore(parts); FillsGranite.MarkDoc(d); return x; });
            Log.Write("tools: granite back on " + r.Done + " shapes, " + r.Missing.Values.Sum() + " missing");
            problems = r.Missing.Count > 0 || r.Failed > 0;
            if (r.Done == 0 && !problems) throw new ToolStop("There is no grayed granite to bring back in this drawing.");
            return Join(r.Done > 0 ? "Granite back on " + Shapes(r.Done) + "." : "", r, "left gray");
        }

        /// <summary>Removes our granite tags from the selection (the visible fill stays as it is).</summary>
        public static string Forget()
        {
            var sel = ToolKit.Selection(1, "Select the shapes whose granite should be forgotten.");
            var tagged = ToolKit.Look(d => FillsGranite.Parts(List(sel)).Count(s => FillsGranite.ReadTag(s) != null));
            if (tagged == 0) throw new ToolStop("The selected shapes carry no DeepCarve granite.");
            if (On(WarnForget) && !ToolDialogs.Confirm("Forget granite",
                    "Forget the granite on " + Shapes(tagged) + "? Their color stays as it is now, but the granite can't be brought back on them.", "Forget", "Cancel"))
                return null;
            int n = ToolKit.Run("Forget granite", d =>
            {
                int count = 0;
                foreach (var s in FillsGranite.Parts(List(sel)))
                    if (FillsGranite.ReadTag(s) != null) { FillsGranite.WriteTag(s, null); count++; }
                FillsGranite.MarkDoc(d);
                return count;
            });
            Log.Write("tools: forgot granite on " + n + " shapes");
            return "Forgot the granite on " + Shapes(n) + ". Their color is unchanged.";
        }

        // ------------------------------------------------------------------ helpers

        public static List<Shape> List(ShapeRange r)
        {
            var l = new List<Shape>();
            if (r != null) foreach (Shape s in r) l.Add(s);
            return l;
        }

        public static string Shapes(int n) => n + (n == 1 ? " shape" : " shapes");

        private static string Join(string line, FillsResult r, string left)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(line)) parts.Add(line);
            if (r.Missing.Count > 0) parts.Add(r.MissingText(left));
            if (r.Failed > 0) parts.Add(Shapes(r.Failed) + " could not be changed (details in the log).");
            return string.Join("\n", parts);
        }
    }
}
