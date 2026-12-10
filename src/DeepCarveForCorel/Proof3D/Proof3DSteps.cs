using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// Crash markers and safety switches for the 3D face pictures (owner, 2026-12-09: "When I link the artboard with the 3D
    /// model and put something on the artboard and open the 3D model the application crashes"; CorelDRAW itself closed, with
    /// no .NET exception in the log, the first time a face page had a real design).
    /// Before each risky CorelDRAW step of <see cref="Proof3DArt"/> (copy, measure, export, shadows, mask-*, close) one line
    /// "step|faceKey|method|utc|pid" is written to %LOCALAPPDATA%\DeepCarveForCorel\3d-step.txt (written through to the disk); after
    /// the step it says "after-" the step (crash review 2026-12-09, 0.1.5: a crash between two steps is named too), and the
    /// file is deleted when the pictures are done. A line still there at the next start means CorelDRAW closed during that step: it is
    /// logged and the step's switch is turned off on this PC (<see cref="TripFor"/>), with a note shown under the 3D views
    /// until Settings &gt; Proofs turns it back on.
    /// The rules are pure (<see cref="RunGate"/>, <see cref="Parse"/>, <see cref="SwitchOf"/>, <see cref="NotesOf"/>),
    /// checked by Proof3DStepsSelfTest without CorelDRAW; the marker folder is <see cref="Folder"/> (a temp folder in the test).
    /// </summary>
    internal static class Proof3DSteps
    {
        // ------------------------------------------------------------------ the switches (this PC only)

        /// <summary>Carving masks (Proof3DCarve.Mask) on this PC.</summary>
        public const string SafeCarve = "proof3d.safe-carve";
        /// <summary>Retired (owner test 2026-12-09: CorelDRAW closed twice right after the copy of the design WITH its face
        /// outline, marker "after-copy-outline"): the old way never copies the outline now, so this switch is no longer listed or
        /// shown. Kept only so the name of an older setting is known.</summary>
        public const string SafeCopyOutline = "proof3d.safe-copy-outline";
        /// <summary>The face designs read as vectors for the 3D views (FaceVector; crash 2026-12-09 21:02: the automatic
        /// refresh no longer makes temporary documents). Off after CorelDRAW closed while reading them: the 3D views show the
        /// stones without their designs (the old picture way stays on a click).</summary>
        public const string SafeVector = "proof3d.safe-vector";
        /// <summary>The second picture without the sunk panels' drawn shadows (carving only).</summary>
        public const string SafeShadowPass = "proof3d.safe-shadow-pass";
        /// <summary>Face design pictures the old way (a temporary document and ExportBitmap; since 2026-12-09 only on the
        /// "Make picture the old way" click, faceArtPicture; owner, 2026-12-10: that button is gone from both pages, so
        /// nothing asks for one any more and this switch is neither listed in Settings nor said under the 3D views). Off after CorelDRAW closed while making one, so the same click
        /// cannot close CorelDRAW again and again.</summary>
        public const string SafeArt = "proof3d.safe-art";

        public static readonly string[] Switches = { SafeCarve, SafeVector, SafeShadowPass, SafeArt };

        /// <summary>The key of a switch's note (why it was turned off; this PC only).</summary>
        public static string NoteKey(string sw) => sw + ".note";

        /// <summary>The note shown under the 3D views while a switch is off after a crash.</summary>
        public static string NoteOf(string sw)
        {
            switch (sw)
            {
                case SafeCarve: return "CorelDRAW closed while making the carved 3D picture last time, so carving is off on this PC. Settings > Proofs can turn it back on.";
                case SafeShadowPass: return "CorelDRAW closed while taking the drawn shadows off the 3D picture last time, so they stay on the picture on this PC. Settings > Proofs can turn it back on.";
                case SafeArt: return "CorelDRAW closed while making a 3D face picture the old way last time, so Make picture the old way is off on this PC. Settings > Proofs can turn it back on.";
                default: return "CorelDRAW closed while reading the face designs for the 3D view last time, so the 3D views show no face designs on this PC. Settings > Proofs can turn them back on.";
            }
        }

        /// <summary>
        /// The switch a step turns off when CorelDRAW closed during it (pure). The vector reading (vec-*, and the face pages'
        /// read before it, sb-read and p3-read; also "after-" one of them, or a marker of the vec-auto or vec-user method) turns
        /// the vector reading off (<see cref="SafeVector"/>). Of the old picture way: mask-* the carving, the shadow pass its
        /// own, and any other step (also the temporary copy's tmp-* steps: copy, measure, export, close, unknown) the old picture
        /// way itself (<see cref="SafeArt"/>; since 2026-12-09 pictures are made only on the user's click, so an older
        /// automatic marker turns that click off too). Null for a step that no longer exists (<see cref="Retired"/>): nothing
        /// is turned off.
        /// </summary>
        public static string SwitchOf(string step, string method = null)
        {
            var s = (step ?? "").Trim();
            var bare = s.StartsWith("after-", StringComparison.Ordinal) ? s.Substring(6) : s;
            var m = (method ?? "").Trim();
            if (Retired(s)) return null;
            // crash review 2026-12-09: the face pages' read at the start of "Make picture the old way" (pic-read; older
            // builds: sb-read or p3-read under a -picture method) belongs to that button, not to the vector reading
            if (bare == "pic-read" || (m.EndsWith("-picture", StringComparison.Ordinal) && (bare == "sb-read" || bare == "p3-read"))) return SafeArt;
            if (bare.StartsWith("vec-", StringComparison.Ordinal) || bare == "sb-read" || bare == "p3-read" || m.StartsWith("vec-", StringComparison.Ordinal)) return SafeVector;
            if (s.StartsWith("mask", StringComparison.Ordinal)) return SafeCarve;
            if (s == "shadows" || s == "export-carved") return SafeShadowPass;
            return SafeArt;
        }

        /// <summary>
        /// Whether a step no longer exists in this build (pure). Crash review 2026-12-09: "copy-outline" (and "after-" it) was
        /// the copy of the design WITH its face outline, where CorelDRAW closed at 21:02 and 21:42; that copy is never made
        /// now. A marker of it left by 0.1.7 turns nothing off (else the first start of this build would turn the whole
        /// "Make picture the old way" off, not the retired copy); CheckLastRun says so in the log.
        /// </summary>
        public static bool Retired(string step)
        {
            var s = (step ?? "").Trim();
            var bare = s.StartsWith("after-", StringComparison.Ordinal) ? s.Substring(6) : s;
            return bare == "copy-outline";
        }

        /// <summary>Whether a marker's method is a user's own request ("sb-user", "p3-fresh", "vec-user", "sb-picture";
        /// pure). Anything else, also an unknown or empty method, counts as an automatic refresh.</summary>
        public static bool IsUserMethod(string method)
        {
            var m = (method ?? "").Trim();
            return m.EndsWith("-user", StringComparison.Ordinal) || m.EndsWith("-fresh", StringComparison.Ordinal) || m.EndsWith("-picture", StringComparison.Ordinal);
        }

        /// <summary>Whether a CorelDRAW tool lets an automatic 3D refresh run (pure): only the Pick, Zoom and Pan tools. Any
        /// other tool in hand (text, shapes, nodes, a DeepCarve tool CorelDRAW does not know: None) means the owner is
        /// drawing (design 2026-12-09: the crash came about 3 s after text was placed with the lettering tool).</summary>
        public static bool LooksOnly(global::Corel.Interop.VGCore.cdrTools t)
            => t == global::Corel.Interop.VGCore.cdrTools.cdrToolPick || t == global::Corel.Interop.VGCore.cdrTools.cdrToolZoom || t == global::Corel.Interop.VGCore.cdrTools.cdrToolPan;

        /// <summary>Whether a switch is on now (default on).</summary>
        public static bool On(string sw)
        {
            try { return ToolSettings.Switch(sw, true); } catch { return true; }
        }

        /// <summary>
        /// The notes of the switches that are off (pure): a switch turned back on shows no note (its note is cleared by
        /// <see cref="Notes"/>); a switch off with no note saved (turned off by hand) shows none either.
        /// </summary>
        public static List<string> NotesOf(Func<string, bool> on, Func<string, string> note)
        {
            var list = new List<string>();
            foreach (var sw in Switches)
            {
                // owner, 2026-12-10: the "Make picture the old way" button is gone, so its switch says nothing any more
                if (on(sw) || sw == SafeArt) continue;
                var n = note(sw);
                if (!string.IsNullOrWhiteSpace(n)) list.Add(n);
            }
            return list;
        }

        /// <summary>The notes shown under the 3D views now; the note of a switch turned back on is cleared.</summary>
        public static List<string> Notes()
        {
            try
            {
                foreach (var sw in Switches)
                    if (On(sw) && ToolSettings.Text(NoteKey(sw)) != null) ToolSettings.SetText(NoteKey(sw), null);
                return NotesOf(On, sw => ToolSettings.Text(NoteKey(sw)));
            }
            catch (Exception ex) { Log.Write("3d proof: the safety notes were not read: " + ex.Message); return new List<string>(); }
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            SettingDef Def(string key, string label, string help) => new SettingDef
            {
                Key = key, Group = "Proofs", Section = "proofs", Label = label, Unit = "on/off", Default = 1, Min = 0, Max = 1, Help = help
            };
            yield return Def(SafeVector, "3D views: read the face designs",
                "On: the 3D Proof and the Shape Builder's 3D view read the face page designs (as shapes, nothing is changed or exported). Turned off on this PC if CorelDRAW closed while reading them; the stones are then shown without their designs.");
            yield return Def(SafeCarve, "3D carving works on this PC",
                "Turned off on this PC if CorelDRAW closed while making a carved 3D picture (the designs are then shown flat). Turn it back on to try again.");
            yield return Def(SafeShadowPass, "3D carving: take the drawn shadows off",
                "Turned off on this PC if CorelDRAW closed while taking the sunk panels' drawn shadows off a 3D picture. Turn it back on to try again.");
            // owner, 2026-12-10: SafeArt (the "Make picture the old way" button) is no longer a setting: the button is gone from
            // both 3D views. The switch itself stays (a marker left by an older build still trips it, harmlessly).
        }

        // ------------------------------------------------------------------ when a picture may be made (pure)

        /// <summary>
        /// Whether the face pictures may be made now (pure; Proof3DStepsSelfTest): null to run, else why it waits. It never runs
        /// re-entrantly: while a face link or Shape Builder action runs (busy), while pictures are being made (exporting),
        /// while another DeepCarve tool works (toolkitRunning) -> "busy"; CorelDRAW's events off (a command group or
        /// Optimization open) -> "busy" for an automatic refresh (the user's own request goes on: nothing of ours is at work
        /// then, and events left off by something else must not make the 3D view wait for ever). Text being typed ->
        /// "typing", a mouse button down -> "mouse" (always). Only for an automatic refresh (review 2026-12-09: the user's own
        /// Update or 3D switch is never held back by these): the Text tool in hand -> "tool", until QuietMs (500 ms) after the last
        /// edit -> "edit", and LinkQuietMs (1000 ms) after the last face link copy -> "link"; design 2026-12-09: any tool but Pick, Zoom or Pan in hand
        /// (<paramref name="otherTool"/>, <see cref="LooksOnly"/>) -> "tool" too. Every request, the user's too, already runs only
        /// once CorelDRAW is idle (the dockers defer faceArt to ApplicationIdle), never inside the page's message.
        /// </summary>
        public static string RunGate(bool busy, bool exporting, bool toolkitRunning, bool eventsOn, bool editingText, bool textTool,
            bool mouseDown, int msSinceLastEdit, int msSinceLinkCopy, bool user, bool otherTool = false)
        {
            if (busy || exporting || toolkitRunning) return "busy";
            if (!eventsOn && !user) return "busy";
            if (editingText) return "typing";
            if (mouseDown) return "mouse";
            if (user) return null;
            if (textTool || otherTool) return "tool";
            if (msSinceLastEdit >= 0 && msSinceLastEdit < QuietMs) return "edit";
            if (msSinceLinkCopy >= 0 && msSinceLinkCopy < LinkQuietMs) return "link";
            return null;
        }

        /// <summary>
        /// Why the face pictures wait right now (<see cref="RunGate"/> on this moment's state), or null to make them now; for
        /// the Shape Builder's 3D view and the 3D Proof alike. Read before ToolKit.Look (which sets the drawing's units).
        /// Anything that cannot be read counts as a reason to wait.
        /// </summary>
        public static string GateNow(bool user)
        {
            var app = ToolKit.App;
            bool eventsOn = false, editing = false, textTool = false, otherTool = false;
            if (app != null)
            {
                try { eventsOn = app.EventsEnabled && !app.Optimization; } catch { eventsOn = false; }
                try { var at = app.ActiveTool; textTool = at == global::Corel.Interop.VGCore.cdrTools.cdrToolDrawText; otherTool = !LooksOnly(at); } catch { editing = true; }
                try { var d = app.ActiveDocument; editing = editing || (d != null && d.SelectionInfo.IsEditingText); } catch { editing = true; }
            }
            bool toolAtWork = ToolKit.Running;
            try { toolAtWork = toolAtWork || ToolCatalog.Active; } catch { }
            return RunGate(SbLinks.Busy, Proof3DArt.Exporting, toolAtWork, eventsOn, editing, textTool, DrawingWatch.MouseDown(),
                Since(DrawingWatch.LastEditTick), Since(SbLinks.LastCopyTick), user, otherTool);
        }

        /// <summary>How long after an edit the face designs wait (owner, 2026-12-09: "it takes a little while for it to update";
        /// 1500 ms before). Never while a mouse button is down, text is typed or a drawing tool is in hand (RunGate).</summary>
        public const int QuietMs = 500;

        /// <summary>How long after a face link copy the face designs wait: a little longer than after an edit (the 1500 ms wait
        /// came after CorelDRAW closed right after a copy, crash review 2026-12-09; the copy's own late events settle first; kept at 1000 ms, review 2026-12-09, until it has been tried in CorelDRAW).</summary>
        public const int LinkQuietMs = 1000;

        /// <summary>For a wait of <see cref="RunGate"/> that ends by itself ("edit", "link"): how many ms are left (pure), so
        /// the page asks again right then; null for the others (the page waits longer and longer).</summary>
        public static int? RetryMs(string gate, int msSinceLastEdit, int msSinceLinkCopy)
        {
            if (gate == "edit") return Math.Max(0, QuietMs - Math.Max(0, msSinceLastEdit));
            if (gate == "link") return Math.Max(0, LinkQuietMs - Math.Max(0, msSinceLinkCopy));
            return null;
        }

        /// <summary>
        /// Owner, 2026-12-10 ("3d: placed 154406 ms after the last edit": the edit was minutes old, the change was a font
        /// CorelDRAW raised no event for): how long ago the change the 3D view is answering was seen (pure). The last edit
        /// heard or found by the check, when that is not much older than the last face link copy (the edit led to the copy,
        /// or there was no copy); else the copy itself (Link Drawing Now, Update: no edit was heard). -1 when neither is
        /// recent (the user only asked: nothing changed), so the page does not log a time from an old edit.
        /// </summary>
        public static int SinceChange(int msSinceLastEdit, int msSinceLinkCopy)
        {
            long e = msSinceLastEdit < 0 ? int.MaxValue : msSinceLastEdit, c = msSinceLinkCopy < 0 ? int.MaxValue : msSinceLinkCopy;
            long s = e <= c + ChangeSpanMs ? e : c;
            return s > ChangeOldMs ? -1 : (int)s;
        }
        /// <summary>An edit at most this much older than the last link copy is the change that copy came from.</summary>
        public const int ChangeSpanMs = 5000;
        /// <summary>A change seen longer ago than this is not what a 3D refresh answers.</summary>
        public const int ChangeOldMs = 60000;

        /// <summary>Milliseconds since an Environment.TickCount (0: never -> int.MaxValue).</summary>
        public static int Since(int tick) => tick == 0 ? int.MaxValue : Math.Max(0, unchecked(Environment.TickCount - tick));

        // ------------------------------------------------------------------ the marker

        /// <summary>The marker's folder (%LOCALAPPDATA%\DeepCarveForCorel; a temp folder in the self-test).</summary>
        internal static string Folder = DefaultFolder();

        private static string DefaultFolder()
        {
            try { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel"); }
            catch { return null; }
        }

        public const string FileName = "3d-step.txt";
        private static string FilePath => string.IsNullOrEmpty(Folder) ? null : Path.Combine(Folder, FileName);

        /// <summary>One marker line read back.</summary>
        internal sealed class Marker
        {
            public string Step, Face, Method;
            public DateTime Utc;
            /// <summary>The CorelDRAW that wrote it (0: a marker without one).</summary>
            public int Pid;
        }

        private static string Clean(string s) => new string((s ?? "").Select(c => c == '|' || char.IsControl(c) ? ' ' : c).ToArray()).Trim();

        /// <summary>The marker line "step|faceKey|method|utc|pid" (pure; no "|pid" when <paramref name="pid"/> is 0). Review
        /// 2026-12-09: the process id, so a second CorelDRAW never reads the live marker of one still running as a crash.</summary>
        public static string Format(string step, string face, string method, DateTime utc, int pid = 0)
            => Clean(step) + "|" + Clean(face) + "|" + Clean(method) + "|" + utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)
               + (pid > 0 ? "|" + pid.ToString(CultureInfo.InvariantCulture) : "");

        /// <summary>A marker read back (pure): null when empty, cut short or garbled (no crash then).</summary>
        public static Marker Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var line = text.Trim();
            if (line.IndexOf('\n') >= 0 || line.IndexOf('\r') >= 0) return null;
            var p = line.Split('|');
            if (p.Length != 4 && p.Length != 5) return null;
            int pid = 0;
            if (p.Length == 5 && (!int.TryParse(p[4].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out pid) || pid <= 0)) return null;
            var step = p[0].Trim();
            if (step.Length == 0 || step.Length > 40 || !step.All(c => (c >= 'a' && c <= 'z') || c == '-')) return null;
            if (!DateTime.TryParse(p[3].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var utc)) return null;
            return new Marker { Step = step, Face = p[1].Trim(), Method = p[2].Trim(), Utc = utc.ToUniversalTime(), Pid = pid };
        }

        private static string _method = "";
        private static int _pid = -1;
        /// <summary>This CorelDRAW's process id (written in each marker; 0 when unknown).</summary>
        internal static int Pid
        {
            get
            {
                if (_pid < 0) { try { using (var p = System.Diagnostics.Process.GetCurrentProcess()) _pid = p.Id; } catch { _pid = 0; } }
                return _pid;
            }
        }
        private static bool _markerBroken, _clearTold;
        // the last line written by THIS process (a marker still holding it was left by a step this process lived through,
        // e.g. when emptying it failed: never read as a crash)
        private static string _lastWritten;
        /// <summary>The last line this process wrote (OwnMarker; the self-test).</summary>
        internal static string LastWritten => _lastWritten;
        // the step marked last, for the "after-" marker Clear leaves
        private static string _lastStep, _lastFace;
        /// <summary>The step and face marked last (null when none): a reader that marks a step of its own inside another one
        /// puts the caller's marker back after it (FaceVector's vec-twin, crash review 2026-12-09).</summary>
        internal static string LastStep => _lastStep;
        internal static string LastFace => _lastFace;

        /// <summary>
        /// The marker left once a step has ended (pure): "after-" and the step, at most 40 characters ("after-copy"; a step
        /// already "after-..." stays as it is). Crash review 2026-12-09 (0.1.5): CorelDRAW closed during an export between
        /// two marked steps and left an empty marker, so nothing was named or turned off; a marker is never empty while the
        /// pictures are being made now: a crash between steps says which step ended last, and turns the general switch off
        /// (the automatic refresh, or the face pictures for the user's own request: <see cref="SwitchOf"/>). Null for no step.
        /// </summary>
        public static string AfterStep(string step)
        {
            var s = new string((step ?? "").Where(c => (c >= 'a' && c <= 'z') || c == '-').ToArray()).Trim('-');
            if (s.Length == 0) return null;
            if (!s.StartsWith("after-", StringComparison.Ordinal)) s = "after-" + s;
            if (s.Length > 40) s = s.Substring(0, 40).TrimEnd('-');
            return s;
        }

        /// <summary>The caller of the pictures now ("sb-auto", "sb-user", "p3" ...), written in each marker.</summary>
        public static void Begin(string method)
        {
            _method = method ?? "";
            _lastStep = null; _lastFace = null;
            CheckLastRun(true);
        }

        /// <summary>Writes the marker for a step about to run (through to the disk: the process may die a moment later).</summary>
        public static void Mark(string step, string face)
        {
            var f = FilePath;
            if (f == null || _markerBroken) return;
            _lastStep = step; _lastFace = face;
            try { WriteLine(f, Format(step, face, _method, DateTime.UtcNow, Pid)); }
            catch (Exception ex) { _markerBroken = true; Log.Write("3d proof: the step marker was not written (" + ex.GetType().Name + "); no more this session"); }
        }

        // one marker line, written through to the disk
        private static void WriteLine(string f, string line)
        {
            Directory.CreateDirectory(Folder);
            var bytes = Encoding.UTF8.GetBytes(line);
            _lastWritten = line;
            using (var fs = new FileStream(f, FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
        }

        /// <summary>The step ended (the process is alive): the marker says "after-" the step (<see cref="AfterStep"/>) until
        /// the next step or <see cref="End"/>; with no step marked it is emptied.</summary>
        public static void Clear()
        {
            var f = FilePath;
            if (f == null || _markerBroken) return;
            try
            {
                var after = AfterStep(_lastStep);
                if (after != null) { WriteLine(f, Format(after, _lastFace, _method, DateTime.UtcNow, Pid)); return; }
                if (!File.Exists(f)) return;
                using (var fs = new FileStream(f, FileMode.Truncate, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough)) fs.Flush(true);
            }
            catch (Exception ex)
            {
                // the line left is this process's own (_lastWritten), so it is never read as a crash while CorelDRAW lives
                if (!_clearTold) { _clearTold = true; Log.Write("3d proof: the step marker was not emptied (" + ex.GetType().Name + "); told once"); }
            }
        }

        /// <summary>Deletes the marker (the pictures are done); tried twice (a virus scanner may hold it a moment).</summary>
        public static void End()
        {
            _lastStep = null; _lastFace = null;
            var f = FilePath;
            if (f == null) return;
            for (int i = 0; i < 2; i++)
            {
                try { if (File.Exists(f)) File.Delete(f); return; }
                catch (Exception ex)
                {
                    if (i == 1) Log.Write("3d proof: the step marker was not deleted (" + ex.GetType().Name + ")");
                    else System.Threading.Thread.Sleep(50);
                }
            }
            // not deleted: emptied instead, so the "after-" marker of a run that ended well is never read as a crash later
            try { using (var fs = new FileStream(f, FileMode.Truncate, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough)) fs.Flush(true); }
            catch { }
        }

        /// <summary>Runs one risky step with its marker written before and emptied after (also when it throws).</summary>
        public static T Step<T>(string step, string face, Func<T> work)
        {
            Mark(step, face);
            try { return work(); }
            finally { Clear(); }
        }

        public static void Step(string step, string face, Action work) => Step<bool>(step, face, () => { work(); return true; });

        /// <summary>The marker text left now (null: none).</summary>
        internal static string ReadMarker()
        {
            var f = FilePath;
            if (f == null) return null;
            try { return File.Exists(f) ? File.ReadAllText(f) : null; } catch { return null; }
        }

        /// <summary>
        /// What a marker left from the last run means (pure): null when there is no crash, else the step and the switch to
        /// turn off.
        /// </summary>
        public static (Marker Marker, string Switch)? TripFor(string markerText) => TripFor(markerText, 0, null, out _);

        /// <summary>
        /// The same, for the CorelDRAW that reads it (pure; review 2026-12-09): a marker written by another CorelDRAW
        /// (not <paramref name="myPid"/>) that is still running (<paramref name="alive"/>) is that one's live step, no crash,
        /// and must be left alone (<paramref name="leave"/>). This process's own lines are OwnMarker's (a marker with this
        /// process id that it did not write is an older CorelDRAW's whose id came round again: a crash).
        /// </summary>
        public static (Marker Marker, string Switch)? TripFor(string markerText, int myPid, Func<int, bool> alive, out bool leave)
        {
            leave = false;
            var m = Parse(markerText);
            if (m == null) return null;
            if (m.Pid > 0 && m.Pid != myPid && alive != null && alive(m.Pid)) { leave = true; return null; }
            return (m, SwitchOf(m.Step, m.Method));
        }

        /// <summary>
        /// Whether a marker read now is one this process wrote itself (pure): its step ran in this CorelDRAW, which is still
        /// alive, so it is no crash (review 2026-12-09: emptying it may have failed, or a docker started mid-step).
        /// </summary>
        public static bool OwnMarker(string markerText, string lastWritten)
            => !string.IsNullOrEmpty(lastWritten) && markerText != null && markerText.Trim() == lastWritten.Trim();

        /// <summary>
        /// At a start (the DeepCarve docker) and before each run of the pictures: a marker left means CorelDRAW closed during
        /// that step. It is logged, the step's switch is turned off on this PC with its note, and the marker is deleted.
        /// <paramref name="fromBegin"/>: called by <see cref="Begin"/> (no export running yet); any other caller does nothing
        /// while pictures are being made (review 2026-12-09: a docker opened while ExportBitmap let messages run would read
        /// the live marker as a crash), and a marker this process wrote itself is never a crash.
        /// </summary>
        public static void CheckLastRun(bool fromBegin = false)
        {
            try
            {
                if (!fromBegin && Proof3DArt.Exporting) return;
                var text = ReadMarker();
                if (text == null) return;
                if (OwnMarker(text, _lastWritten)) { End(); return; }
                var trip = TripFor(text, Pid, CrashGuard.Alive, out var leave);
                // written by another CorelDRAW still running: its live step, never deleted or read as a crash here
                if (leave) return;
                End();
                if (trip == null) return;
                var (m, sw) = trip.Value;
                if (sw == null)
                {
                    Log.Write("3d proof: CorelDRAW closed during 3D step " + m.Step + " on face " + (m.Face.Length > 0 ? m.Face : "?")
                        + " (" + (m.Method.Length > 0 ? m.Method : "?") + ", " + m.Utc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC) in an older build;"
                        + " that step no longer runs (the face outline is never copied now), so nothing is turned off");
                    return;
                }
                Log.Write("3d proof: CorelDRAW closed during 3D step " + m.Step + " on face " + (m.Face.Length > 0 ? m.Face : "?")
                    + " (" + (m.Method.Length > 0 ? m.Method : "?") + ", " + m.Utc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC); "
                    + sw + " turned off on this PC");
                try
                {
                    ToolSettings.SetSwitch(sw, false);
                    ToolSettings.SetText(NoteKey(sw), NoteOf(sw));
                }
                catch (Exception ex) { Log.Write("3d proof: the safety switch was not saved: " + ex.Message); }
            }
            catch (Exception ex) { Log.Write("3d proof: the last run's step marker was not read: " + ex.Message); }
        }
    }
}
