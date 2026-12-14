using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DeepCarve.Corel.Proof3D;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The Shape Builder page's actions (panel "sb"), exactly as docs\ShapeBuilder_Bridge.md section 3 lists them:
    /// (round 17, owner 2026-12-08: also log, chunk and export3d) hello, store.list, store.set, store.del, granites, fills, insert, readSelection, sizes, pricing,
    /// facesToPages, linkFaces, facePages, faceArt (owner, 2026-12-08: the face designs on the builder's own 3D view), and (2026-12-07) quote.send, quote.state and quote.customers, and change.compare, change.draft, change.send, change.cancel and change.open (Request Change, round 7 batch cr; change.open round 9 review). (saveFile and saveDesignedFaces were taken out with the Save buttons, 2026-12-06.)
    /// Called on CorelDRAW's thread by <see cref="ShapeBuilderDocker"/>; throws <see cref="ToolStop"/> for a plain note.
    /// No reply or event ever carries the DeepCarve access token, cookies or the user's e-mail.
    /// </summary>
    internal static class SbHost
    {
        public static async Task<object> Call(string action, JObject args)
        {
            switch (action)
            {
                case "hello": return await HelloAsync();
                case "store.list": return SbStore.List(args);
                // saving and deleting in the shared folder: refused without Admin rights from the account (SbStore.Set and Delete
                // start with SbStore.RequireAdmin, owner Q11); no other action writes to the shared folder
                case "store.set": return SbStore.Set(args);
                case "store.del": return SbStore.Delete(args);
                case "granites":
                    try { return SbGranites.BridgeList(); }
                    catch (Exception ex) { Log.Write("shape builder: granite library not read: " + ex.Message); return new { granites = new object[0] }; }
                case "fills":
                    try { return SbGranites.BridgeFills(args); }
                    catch (Exception ex) { Log.Write("shape builder: granite pictures not read: " + ex.Message); return new { granite = (string)null, key = (string)null, name = (string)null, finishes = new JObject(), notes = new string[0] }; }
                case "insert": return Insert(args);
                case "readSelection": return SbDraw.Load();
                // owner, 2026-12-09: the Shape Builder project kept in the drawing (SbProject)
                case "project.read": return SbProject.PageEvent(ToolKit.App?.ActiveDocument);
                case "project.forget": return SbProject.Forget(args);
                case "sizes": return await SbPricing.SizesBridgeAsync(args);
                // the background price check is off (owner, 2026-12-07): an older page gets every line unpriced, no call
                case "pricing": return SbPricing.PricingBridgeOff(args);
                // Request Quote (the navy button at the end of the steps): only when the user presses it (SbQuote)
                case "quote.send": return await SbQuote.SendAsync(args);
                case "quote.state": return SbQuote.State(args);
                // the funeral homes or retailers and their contacts for a new quote (round 7, batch cp): read only, at the press;
                // names only, never an e-mail (SbCustomers)
                case "quote.customers": return await SbCustomers.ListAsync(args);
                // Request Change, for a stone in an ORDER's drawing (round 7, batch cr; owner answer 5): only on a press, one
                // window the user confirms; the POST stays off unless Settings turns it on on this PC (SbOrderChange, OrderChange)
                case "change.compare": return SbOrderChange.Compare(args);
                case "change.draft": return await SbOrderChange.DraftAsync(args);
                case "change.send": return await SbOrderChange.SendAsync(args);
                case "change.cancel": return SbOrderChange.Cancel(args);
                case "change.open": return SbOrderChange.OpenPage(args);
                case "facesToPages": return SbFaces.Place(args);
                case "linkFaces": return SbLinks.LinkNow(args);
                case "facePages": return SbLinks.Count(args);
                case "faceArt": return FaceArt(args);
                // owner, 2026-12-10: the page says whether its 3D view shows a stone; the check for changes CorelDRAW raises
                // no event for (a text's font, fill or size) runs only then (SbLinks.Poll.cs)
                case "view3d":
                    SbLinks.PollView(args?["on"] != null && args["on"].Type == JTokenType.Boolean && (bool)args["on"]);
                    return new { };
                // design 2026-12-09: the old picture of one face (a temporary document and ExportBitmap), only on a click.
                // Owner, 2026-12-10: the page's "Make picture the old way" button is gone, so this page never asks for it
                // (kept for an older page still open during an update)
                case "faceArtPicture": return FaceArtPicture(args);
                // round 17 (owner, 2026-12-08): a line in the add-on's log from the page (why a face design is not shown on
                // the 3D view), the pieces of a 3D file the page made, and Export 3D (the whole project with its designs)
                case "log": return LogLine(args);
                case "chunk": return Proof3DSave.Chunk(args);
                case "export3d": return await SbExport3D.Export(args);
                case "saveStep": return await DeepCarve.Corel.Proof3D.Exact3D.Save(args);   // exact 3D (OpenCascade): the STEP file
                // owner, 2026-12-10: "Open folder" of a 3D file saved in this session (the order's 3D folder, Order3D.cs)
                case "open3d": return DeepCarve.Corel.Proof3D.Order3D.Reveal(args);
                // Move3D step 3 (owner, 2026-12-14): the 3D view bar's Auto scale / Center check boxes save their setting
                case "setting": return SetSetting(args);
                default:
                    throw new ToolStop("The Shape Builder asked for something this add-on does not know (" + action + "). Install the latest DeepCarve add-on.");
            }
        }

        /// <summary>
        /// The actions that work on the drawing (draw, link, read the face pages, the 3D pictures, the save dialog of Export
        /// 3D): crash review 2026-12-09 (owner: "after I added a base and then a polish margin on the base it crashed"), one
        /// at a time. A dialog or a CorelDRAW call that lets messages run could otherwise start a second one inside the first
        /// (ShapeBuilderDocker refuses it with a plain note, a faceArt answers busy). Pure (CrashGuardSelfTest).
        /// </summary>
        internal static bool TouchesDrawing(string action)
        {
            switch (action ?? "")
            {
                case "insert": case "faceArt": case "faceArtPicture": case "linkFaces": case "facesToPages": case "export3d": case "saveStep":
                case "readSelection": case "project.read": case "project.forget": case "change.compare":
                    return true;
                default: return false;
            }
        }

        /// <summary>setting { key, on }: saves one of the Shape Builder's own on/off settings from the page (Move3D step 3: the
        /// stretch arrow's Auto scale and Center, on the 3D view bar). Only those keys are taken; anything else is refused.
        /// -> { settings } (as the settings event).</summary>
        private static object SetSetting(JObject args)
        {
            var key = (string)args?["key"];
            if (!SettingFromPage(key)) throw new ToolStop("The Shape Builder can't change that setting here. Use DeepCarve Settings.");
            var on = args["on"];
            if (on == null || on.Type != JTokenType.Boolean) throw new ToolStop("The setting was not saved: on or off is missing.");
            ToolSettings.SetSwitch(key, (bool)on);
            return new { settings = ShapeBuilderTools.PageSettings() };
        }

        /// <summary>The settings the page may save itself (Move3D step 3): the stretch arrow's two check boxes only. Pure.</summary>
        internal static bool SettingFromPage(string key) =>
            key == ShapeBuilderTools.StretchAutoKey || key == ShapeBuilderTools.StretchCenterKey;

        /// <summary>log { text }: one line "shape builder: ..." in the add-on's log, at most 400 characters, on one line
        /// (owner, 2026-12-08). -> {}</summary>
        private static object LogLine(JObject args)
        {
            var text = LogText((string)args?["text"]);
            if (text.Length > 0) Log.Write("shape builder: " + text);
            return new { };
        }

        /// <summary>The page's log text made safe for one log line: line breaks and control characters become spaces, cut
        /// to 400 characters. Pure.</summary>
        internal static string LogText(string text)
        {
            var s = new string((text ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return s.Length > 400 ? s.Substring(0, 400) : s;
        }

        // ------------------------------------------------------------------ faceArt (owner, 2026-12-08)

        /// <summary>
        /// faceArt { stone, fresh, mark }: each face page's design of the stone being edited, for the builder's own 3D view
        /// (owner, 2026-12-08: "I did link it and the text is still not showing up on the 3D model"). Since 2026-12-09 read as
        /// vectors (FaceVector: no temporary document, no export; the page draws them). -> { token: null, faces: [{ stone, key,
        /// label, face, vec }], notes, mark }; { same: true, mark } when the face pages did not change since
        /// <c>mark</c> (nothing is made); { busy: true, wait } when the owner is at work in the drawing (an automatic look
        /// waits: making the pictures switches documents and pages). fresh: every picture is made again. user: the user
        /// asked for it just now (switched to the 3D view, or clicked Update), so it is not put off for the owner at work
        /// (owner, 2026-12-09: "the engraving does not show ... and NO yellow note": a look put off and never retried).
        /// </summary>
        private static object FaceArt(JObject args)
        {
            var stone = ((string)args?["stone"] ?? "").Trim();
            if (stone.Length == 0) return new { token = (string)null, faces = new object[0], notes = new string[0], mark = (string)null };
            bool fresh = args?["fresh"] != null && args["fresh"].Type == JTokenType.Boolean && (bool)args["fresh"];
            bool user = args?["user"] != null && args["user"].Type == JTokenType.Boolean && (bool)args["user"];
            var was = (string)args?["mark"];
            try { if (ToolKit.Doc == null) throw new ToolStop(Proof3DStone.NoDrawing); }
            catch (ToolStop) { throw new ToolStop("Open the drawing with this stone first."); }
            // crash review (owner 2026-12-09: CorelDRAW closed right after a face link copy): never re-entrant, never inside
            // a face link, another export, another tool's step or a command group, never while the owner types or drags, and
            // not until a moment after the last edit and the last face link copy (Proof3DSteps.RunGate, QuietMs, LinkQuietMs). The user's own request
            // (switch to 3D, Update) is never held back by the Text tool, an edit or a link copy just
            // made (review 2026-12-09); it too runs only once CorelDRAW is idle (ShapeBuilderDocker defers every faceArt).
            // crash review 2026-12-09: only the user's own request (user) skips the tool, edit and link waits; fresh (a stone
            // just opened, also by itself from what is selected in CorelDRAW) only ignores the old mark
            bool asked = user;
            var gate = Proof3DSteps.GateNow(asked);
            // owner, 2026-12-09 ("it takes a little while for it to update"): a wait that ends by itself (an edit or a link copy
            // just made) says how long is left, so the page asks again right then instead of 2.5 s later
            if (gate != null) return new { busy = true, wait = gate, retryMs = Proof3DSteps.RetryMs(gate, Proof3DSteps.Since(DrawingWatch.LastEditTick), Proof3DSteps.Since(SbLinks.LastCopyTick)) };
            // owner, 2026-12-10: counted from the change this answers (the edit heard, the change the check found, or the link
            // copy of Link Drawing Now / Update), never from an edit minutes old
            int sinceEdit = Proof3DSteps.SinceChange(Proof3DSteps.Since(DrawingWatch.LastEditTick), Proof3DSteps.Since(SbLinks.LastCopyTick));
            var readClock = System.Diagnostics.Stopwatch.StartNew();
            // crash review 2026-12-09 (0.1.5): a marker left by the vector reading below (vec-*; older builds: sb-read)
            // or by a picture turns its switch off now, before anything of the drawing is read
            Proof3DSteps.CheckLastRun();
            // CorelDRAW closed while reading the face designs: on this PC they are not read at all (the note says so and where
            // to turn it back on), so the same refresh cannot close CorelDRAW again
            if (!Proof3DSteps.On(Proof3DSteps.SafeVector))
                return new { token = (string)null, faces = new object[0], notes = Proof3DSteps.Notes().ToArray(), mark = was, asked = new string[0] };
            // crash review 2026-12-09: ONE marker (method vec-auto or vec-user) round everything of the drawing this does: the
            // unit change of ToolKit.Look and its undoing (vec-unit), the owner-at-work check and the face pages' read
            // (vec-read), and the designs (FaceVector's own vec-* steps). A crash anywhere in it turns the vector reading off
            Proof3DSteps.Begin(asked ? "vec-user" : "vec-auto");
            try
            {
                Proof3DSteps.Mark("vec-unit", stone);
                return ToolKit.Look<object>(d =>
                {
                    Proof3DSteps.Mark("vec-read", stone);
                    // review, owner 2026-12-08: the owner at work is checked FIRST, so an automatic look while the Text tool is in hand
                    // never reads every face page's design on CorelDRAW's thread (it only answers busy)
                    // review, owner 2026-12-09: the user's own request skips only the Text tool in hand; text being typed or a mouse
                    // button down still waits (the pictures switch documents, which would end the edit), and the reason goes back
                    // so the note says what to do (DrawingWatch.ArtWait)
                    var wait = DrawingWatch.ArtWaitNow(d, asked);
                    if (wait != null) return new { busy = true, wait };
                    // crash review 2026-12-09 (0.1.5, owner: "after I added a base and then a polish margin on the base it
                    // crashed", no marker left): the face pages' designs are read on every faceArt, the cheap "unchanged" one
                    // too, before any picture is made, so that read is a marked step of its own (a crash in it is named at the
                    // next start and turns the vector reading off on this PC, Proof3DSteps.SafeVector)
                    List<Proof3DStone.FaceMark> marks;
                    string now;
                    marks = Proof3DStone.FaceMarks(d, new List<string> { stone });
                    // another drawing in front (no face page of this stone and the stone not in it): the pictures already shown
                    // stay, instead of the designs dropping off until the stone's own drawing is in front again
                    if (marks.Count == 0 && !string.IsNullOrEmpty(was) && SbLinks.MainPage(d, stone) == null)
                        return new { same = true, mark = was };
                    now = ArtMark(d, stone, marks);
                    if (!fresh && !string.IsNullOrEmpty(was) && was == now) return new { same = true, mark = now };
                    if (marks.Count == 0)
                    {
                        // owner, 2026-12-09: never silent; said under the 3D view and in the log
                        Log.Write("shape builder 3d: no face page of stone " + stone + " in this drawing");
                        return new { token = (string)null, faces = new object[0], notes = new[] { NoFacePages }, mark = now, asked = new string[0] };
                    }
                    // design 2026-12-09 (crash at 21:02 right after the automatic refresh copied the design into a temporary
                    // document): the designs are read as vectors where they are (FaceVector), never copied or exported; the
                    // page draws them. The old picture is made only on a click (faceArtPicture)
                    var r = JObject.FromObject(FaceVector.Faces(d, marks, "sb", asked, owned: true));
                    r["mark"] = now;
                    // owner, 2026-12-09: how long after the last edit this answer is, and how long the read took (the page logs
                    // the time from the edit to the designs placed)
                    r["sinceEdit"] = sinceEdit;
                    r["readMs"] = (int)readClock.ElapsedMilliseconds;
                    return r;
                });
            }
            finally { Proof3DSteps.End(); }
        }

        /// <summary>
        /// faceArtPicture { stone, key }: the picture of ONE face design the old way (Proof3DArt.Export: a temporary document
        /// and ExportBitmap), for a face the vector reading could not read (a picture, a PowerClip, an effect). Only on the
        /// user's click under the 3D view, after the page warned "CorelDRAW has closed while doing this before". Waits like the
        /// user's own refresh (Proof3DSteps.GateNow), and is off on a PC where it closed CorelDRAW (SafeArt).
        /// -> { token, faces, notes, asked, skipped } (Export's answer) or { busy, wait }.
        /// </summary>
        private static object FaceArtPicture(JObject args)
        {
            var stone = ((string)args?["stone"] ?? "").Trim();
            var key = ((string)args?["key"] ?? "").Trim();
            if (stone.Length == 0 || key.Length == 0) throw new ToolStop("No face was named for the picture.");
            try { if (ToolKit.Doc == null) throw new ToolStop(Proof3DStone.NoDrawing); }
            catch (ToolStop) { throw new ToolStop("Open the drawing with this stone first."); }
            var gate = Proof3DSteps.GateNow(true);
            if (gate != null) return new { busy = true, wait = gate };
            Proof3DSteps.CheckLastRun();
            if (!Proof3DSteps.On(Proof3DSteps.SafeArt))
                return new { token = (string)null, faces = new object[0], notes = Proof3DSteps.Notes().ToArray(), asked = new string[0] };
            return ToolKit.Look<object>(d =>
            {
                var wait = DrawingWatch.ArtWaitNow(d, true);
                if (wait != null) return new { busy = true, wait };
                List<Proof3DStone.FaceMark> marks;
                Proof3DSteps.Begin("sb-picture");
                try
                {
                    // crash review 2026-12-09: its own step name (pic-read), so a crash here turns this button off
                    Proof3DSteps.Mark("pic-read", stone);
                    marks = Proof3DStone.FaceMarks(d, new List<string> { stone }).Where(m => m.Face.Key == key).ToList();
                }
                finally { Proof3DSteps.End(); }
                if (marks.Count == 0) throw new ToolStop("That face page was not found in this drawing.");
                Log.Write("shape builder 3d: picture the old way asked for " + key);
                return Proof3DArt.Export(d, new List<string> { stone }, true, marks, Proof3DArt.ForBuilder, "picture");
            });
        }

        /// <summary>The note under the 3D view when the drawing has no face page of the stone being edited.</summary>
        internal const string NoFacePages = "No face page of this stone was found in this drawing.";

        // the face pages' own mark for one stone (the drawing's words and each face page's mark; Proof3DStone.DrawingMarkOf)
        private static string ArtMark(global::Corel.Interop.VGCore.Document d, string stone, List<Proof3DStone.FaceMark> marks)
        {
            string file = "", title = "";
            try { file = d.FullFileName ?? ""; } catch { }
            try { title = d.Title ?? ""; } catch { }
            // review 2026-12-09: with the carving settings, so turning the carving off or changing a depth draws the designs
            // again (the page sends back the old mark otherwise, and the add-on answers "same")
            string carve = "";
            try { carve = Proof3DCarve.SettingsMark(); } catch { }
            return Proof3DStone.DrawingMarkOf(file + "|" + title + "|" + carve, new List<(string, string)> { (stone, "") },
                marks.Select(m => (m.Face.Stone, m.Face.Key, FaceSized(m.Mark, m.Face.W, m.Face.H))).ToList());
        }

        // review, owner 2026-12-08: each face's size goes into its mark, so a stone resized and updated (the design put back
        // unchanged on a bigger face page) makes new pictures instead of keeping the old ones the 3D view no longer fits
        internal static string FaceSized(string mark, double w, double h)
        {
            return (mark ?? "") + "@" + w.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + "x" + h.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ insert

        /// <summary>
        /// Bridge 3.4 "insert". With updateFaces: true and faces (as facesToPages sends them) when an existing stone is
        /// updated, its face pages are rebuilt to the new sizes and finishes in the SAME undo step: first anything drawn on
        /// either side since the last page switch is linked (the page in front wins), then the stone is replaced, then the
        /// face pages are rebuilt (designs kept) and their designs put on the new stone (SbFaces.UpdatePages).
        /// </summary>
        private static object Insert(JObject args)
        {
            var stone = (string)args["stone"];
            // owner, 2026-12-09 (one Import / Update button): syncFaces: the stone AND its face pages in one step, the first time
            // too (no stone yet: the pages are made for the stone just drawn); SbFaces.Apply. updateFaces: the older update
            // that only rebuilds the pages a stone already has (SbFaces.UpdatePages)
            bool sync = args["syncFaces"]?.Type == JTokenType.Boolean && (bool)args["syncFaces"] && args["faces"] is JArray sarr && sarr.Count > 0;
            bool faces = sync || (!string.IsNullOrEmpty(stone) && ((bool?)args["updateFaces"] ?? false) && args["faces"] is JArray arr && arr.Count > 0);
            // Update clicked while a face page is in front: the stone is looked for on the active page only, so its main
            // page comes to the front first (else a second stone would be drawn on the face page)
            // crash review 2026-12-09: Busy is put back as it was (not to false), so an update never ends the hold of a link
            // or a 3D picture export that is still running around it
            bool wasBusy = SbLinks.Busy;
            var cameFrom = ToStonePage(stone);
            if (!faces)
            {
                // the face pages stay as they are; the new end view (and face views) show their granite again in the same step.
                // Busy: the update's own end (ToolFinished) sets off no link of its own, so the update stays one undo step and
                // one Ctrl+Z takes it back; the next edit or page switch links as usual
                SbLinks.Busy = true;
                // 2026-12-08: face pages imported before the stone was drawn are linked with it now (SbLinks.Adopt, owner),
                // and missing face views are laid out (DressViews): with face pages in the drawing this is one step record of
                // the face links, as the update with its face pages is (a drawing with no face page: as before, none)
                bool noted0 = false;
                try { noted0 = ToolKit.Look(d => AnyFacePage(d) && SbLinks.Begin(d)); }
                catch (Exception ex) { Log.Write("shape builder: face links not noted before the stone: " + ex.Message); }
                try
                {
                    return SbDraw.Build(args, null, (d, id, notes) =>
                    {
                        try { SbLinks.Adopt(d, id, stone, notes); }
                        catch (Exception ex) { Log.Write("shape builder: face pages not linked with the new stone: " + ex.Message); }
                        SbLinks.DressViews(d, id, notes);
                    });
                }
                finally
                {
                    if (noted0)
                    {
                        try { ToolKit.Look(d => { SbLinks.End(d, true); return 0; }); }
                        catch (Exception ex) { SbLinks.Abandon(); Log.Write("shape builder: face links not noted after the stone: " + ex.Message); }
                    }
                    BackTo(cameFrom); SbLinks.Busy = wasBusy;
                }
            }
            SbLinks.Busy = true;
            // the whole update (stone and face pages) is one step record of the face links: Undo of it puts the face page
            // marks and linked-copy tags back too, so the page activation Undo raises links nothing (and Redo stays)
            bool noted = false;
            try { noted = ToolKit.Look(d => SbLinks.Begin(d)); }
            catch (Exception ex) { Log.Write("shape builder: face links not noted before the update: " + ex.Message); }
            try
            {
                return SbDraw.Build(args,
                    (d, notes) =>
                    {
                        try
                        {
                            global::Corel.Interop.VGCore.Page front = cameFrom;
                            if (front == null) { try { front = d.ActivePage; } catch { } }
                            // a stone drawn for the first time has nothing linked yet
                            if (!string.IsNullOrEmpty(stone)) SbLinks.Sync(d, stone, front, null, notes);
                        }
                        catch (Exception ex) { Log.Write("shape builder: face designs not linked before the update: " + ex.Message); }
                    },
                    (d, id, notes) =>
                    {
                        // pages of the stone that was being edited, when it was drawn again as a new stone (its old parts
                        // were gone), or pages with no stone yet: taken over first, so they are brought up to date too
                        // (2026-12-08, owner: faces imported before the stone link once it is drawn)
                        try { SbLinks.Adopt(d, id, stone, notes, false); }
                        catch (Exception ex) { Log.Write("shape builder: face pages not linked with the new stone: " + ex.Message); }
                        try { if (sync) SbFaces.Apply(d, id, args, notes); else SbFaces.UpdatePages(d, id, args, notes); }
                        catch (ToolStop ex) { notes.Add(ex.Message); }
                        catch (Exception ex)
                        {
                            Log.Write("shape builder: face pages not updated: " + ex.Message);
                            notes.Add("The stone is in the drawing, but its face pages could not be brought up to date: click Update again.");
                        }
                    });
            }
            finally
            {
                try { ToolKit.Look(d => { SbLinks.End(d, noted); return 0; }); }
                catch (Exception ex) { if (noted) SbLinks.Abandon(); Log.Write("shape builder: face links not noted after the update: " + ex.Message); }
                BackTo(cameFrom);
                SbLinks.Busy = wasBusy;
            }
        }

        // true when the drawing has an engraving face page
        private static bool AnyFacePage(global::Corel.Interop.VGCore.Document d)
        {
            try { foreach (global::Corel.Interop.VGCore.Page p in d.Pages) if (SbLinks.Mark(p) != null) return true; }
            catch { }
            return false;
        }

        // the face page that was in front when Update was clicked comes back to the front (no sync: Busy)
        private static void BackTo(global::Corel.Interop.VGCore.Page page)
        {
            if (page == null) return;
            bool was = SbLinks.Busy;
            SbLinks.Busy = true;
            try { page.Activate(); }
            catch (Exception ex) { Log.Write("shape builder: the face page was not brought back to the front: " + ex.Message); }
            finally { SbLinks.Busy = was; }
        }

        // the face page in front when the stone's main page was brought to the front for an update, else null
        private static global::Corel.Interop.VGCore.Page ToStonePage(string stone)
        {
            if (string.IsNullOrEmpty(stone)) return null;
            try
            {
                var d = ToolKit.App?.ActiveDocument;
                if (d == null) return null;
                var page = d.ActivePage;
                if (page == null || SbLinks.Mark(page) == null) return null;
                var main = SbLinks.MainPage(d, stone);
                if (main == null) return null;
                bool was = SbLinks.Busy;
                SbLinks.Busy = true;
                try { main.Activate(); }
                finally { SbLinks.Busy = was; }
                return page;
            }
            catch (Exception ex) { Log.Write("shape builder: the stone's page was not brought to the front: " + ex.Message); return null; }
        }

        // ------------------------------------------------------------------ hello

        private static async Task<object> HelloAsync()
        {
            string version = null;
            try { version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(); } catch { }
            bool signedIn = SbPricing.SignedIn;
            var order = OrderNow();
            if (order != null && signedIn)
            {
                // the family name, when DeepCarve answers quickly (never the customer's e-mail)
                try
                {
                    var client = AddonRuntime.Client;
                    var task = client.GetOrderAsync(order.number);
                    if (await Task.WhenAny(task, Task.Delay(3000)) == task && task.Status == TaskStatus.RanToCompletion && task.Result != null)
                        order.family = task.Result.FamilyLastName;
                }
                catch (Exception ex) { Log.Write("shape builder: order family not read: " + ex.GetType().Name); }
            }
            return new
            {
                version = version ?? "",
                signedIn,
                // the DeepCarve tools are locked (no active subscription): the page says so, with Sign in
                locked = !SubscriptionLock.IsOpen,
                // the DeepCarve account decides (owner Q11, 2026-12-07): role "admin" or the pricing settings permission;
                // signed out or any other account: false, and the page hides its Admin switch and the shape Save and edit
                // controls (ShapeBuilderTools.Admin)
                admin = ShapeBuilderTools.Admin,
                order,
                settings = ShapeBuilderTools.PageSettings()
            };
        }

        internal sealed class OrderInfo
        {
            public string number, family, folder;
            /// <summary>The order was changed in DeepCarve since this PC opened it, as the kept order list says (no call;
            /// Connection\OrderWatch.cs). The page shows "Changed in DeepCarve" beside the order.</summary>
            public bool changed;
        }

        /// <summary>The order drawing in front: { number, family, folder } or null (family is filled in by hello only).</summary>
        internal static OrderInfo OrderNow()
        {
            var (order, folder) = DocOrder();
            if (order == null) return null;
            bool changed = false;
            try { changed = (AddonRuntime.Client as Connection.SessionBridgeClient)?.ChangedNow(order) == true; } catch { }
            return new OrderInfo { number = order, folder = folder, family = null, changed = changed };
        }

        private static (string Order, string Folder) DocOrder()
        {
            try
            {
                var app = ToolKit.App;
                if (app == null || app.Documents.Count == 0) return (null, null);
                return SbFaces.OrderOf(app.ActiveDocument);
            }
            catch { return (null, null); }
        }
    }
}
