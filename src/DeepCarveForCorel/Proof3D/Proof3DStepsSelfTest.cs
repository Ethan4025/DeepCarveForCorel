using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepCarve.Corel.Proof3D;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The 3D face pictures' crash safety without CorelDRAW (tools\check-build.ps1 runs it: 'Proof3DStepsSelfTest' is in its
    /// list): the crash marker's format, a leftover marker -> the switch it turns off, the switches' notes, when the pictures
    /// may be made (Proof3DSteps.RunGate) and the 0 x 0 design never activating a page. The marker is written in a temp
    /// folder only (deleted after); the real %LOCALAPPDATA% and tools.json are never touched.
    /// </summary>
    internal static class Proof3DStepsSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.Message); } }

            Try("marker format", () =>
            {
                var at = new DateTime(2026, 12, 9, 18, 13, 49, DateTimeKind.Utc);
                var line = Proof3DSteps.Format("mask-recolour", "main.front", "sb-auto", at);
                var m = Proof3DSteps.Parse(line);
                Check(m != null && m.Step == "mask-recolour" && m.Face == "main.front" && m.Method == "sb-auto" && m.Utc == at, "marker: the line reads back as written");
                var odd = Proof3DSteps.Parse(Proof3DSteps.Format("copy", "a|b\nc", "x|y", at));
                Check(odd != null && odd.Step == "copy" && odd.Face == "a b c" && odd.Method == "x y", "marker: a | or a line break in a face key cannot break the line");
                Check(Proof3DSteps.Parse(null) == null && Proof3DSteps.Parse("") == null && Proof3DSteps.Parse("  \r\n") == null, "marker: an empty file is no crash");
                Check(Proof3DSteps.Parse(line.Substring(0, line.Length - 12)) == null || Proof3DSteps.Parse(line.Substring(0, line.Length - 12)).Step == "mask-recolour",
                      "marker: a line cut in its time is no crash or still names its step");
                Check(Proof3DSteps.Parse("mask-recolour|main.fr") == null && Proof3DSteps.Parse("mask") == null, "marker: a line cut short is no crash");
                Check(Proof3DSteps.Parse("\u0000\u0000\u0000\u0000") == null && Proof3DSteps.Parse("Copy!|x|y|2026-12-09T00:00:00Z") == null
                      && Proof3DSteps.Parse("copy|x|y|not a time") == null && Proof3DSteps.Parse("copy|x|y|2026-12-09T00:00:00Z|more") == null
                      && Proof3DSteps.Parse("copy|x|y|2026-12-09T00:00:00Z\ncopy|x|y|2026-12-09T00:00:00Z") == null, "marker: a garbled file is no crash");
            });

            Try("leftover marker to switch", () =>
            {
                var steps = new[] { "copy", "measure", "export", "shadows", "export-carved", "mask-unfold", "mask-recolour", "mask-curves", "mask-export", "close" };
                foreach (var s in steps)
                {
                    var sw = Proof3DSteps.SwitchOf(s);
                    Check(Proof3DSteps.Switches.Count(x => x == sw) == 1, "switch: step " + s + " maps to exactly one switch");
                }
                Check(steps.Where(s => s.StartsWith("mask")).All(s => Proof3DSteps.SwitchOf(s) == Proof3DSteps.SafeCarve), "switch: every mask step turns the carving off");
                Check(Proof3DSteps.SwitchOf("shadows") == Proof3DSteps.SafeShadowPass && Proof3DSteps.SwitchOf("export-carved") == Proof3DSteps.SafeShadowPass, "switch: the shadow pass its own");
                // crash review 2026-12-09: the copy with the outline is retired; a 0.1.7 marker of it (21:42: after-copy-outline,
                // sb-picture) turns nothing off, so the first start of this build keeps Make picture the old way on
                Check(Proof3DSteps.SwitchOf("copy-outline") == null && Proof3DSteps.SwitchOf("after-copy-outline", "sb-picture") == null && !Proof3DSteps.Switches.Contains(Proof3DSteps.SafeCopyOutline)
                      && Proof3DSteps.Retired("after-copy-outline") && !Proof3DSteps.Retired("copy") && !Proof3DSteps.Retired("after-copy"),
                    "switch: the copy with the outline is retired (an older marker of it turns nothing off)");
                var old017 = Proof3DSteps.TripFor(Proof3DSteps.Format("after-copy-outline", "main.back", "sb-picture", DateTime.UtcNow));
                Check(old017 != null && old017.Value.Switch == null && old017.Value.Marker.Step == "after-copy-outline", "switch: the 21:42 marker is read (logged) and turns nothing off");
                Check(new[] { "tmp-unit", "tmp-page", "tmp-shapes", "tmp-frame", "after-tmp-frame", "page-check" }.All(s => Proof3DSteps.SwitchOf(s, "sb-picture") == Proof3DSteps.SafeArt),
                    "switch: the temporary copy's own steps turn the old picture way off");
                Check(new[] { "copy", "measure", "export", "close" }.All(s => Proof3DSteps.SwitchOf(s) == Proof3DSteps.SafeArt), "switch: copy, measure, export and close turn the old picture way off");
                // review 2026-12-09: a crash in the user's own request turns the face pictures off (else the same click closes
                // CorelDRAW every time); the carving, shadow and outline steps keep their own switch whoever asked
                foreach (var um in new[] { "sb-user", "sb-fresh", "p3-fresh", "sb-picture", "p3-picture" })
                {
                    Check(new[] { "copy", "measure", "export", "close" }.All(s => Proof3DSteps.SwitchOf(s, um) == Proof3DSteps.SafeArt), "switch: a crash in the user's request (" + um + ") turns the face pictures off");
                    Check(Proof3DSteps.SwitchOf("mask-export", um) == Proof3DSteps.SafeCarve && Proof3DSteps.SwitchOf("shadows", um) == Proof3DSteps.SafeShadowPass
                          , "switch: the own switches whoever asked (" + um + ")");
                }
                // design 2026-12-09: pictures are made only on a click now; an older automatic marker turns the old way off
                foreach (var am in new[] { "sb-auto", "p3-auto", "", null, "user" })
                    Check(Proof3DSteps.SwitchOf("export", am) == Proof3DSteps.SafeArt, "switch: an older automatic (or unknown) picture marker turns the old picture way off (" + (am ?? "null") + ")");
                // design 2026-12-09: the vector reading and the face pages' read before it turn the vector reading off, whoever asked
                foreach (var vm in new[] { "vec-auto", "vec-user", "sb-auto", "sb-user", "p3-auto", "p3-user" })
                    foreach (var vs in new[] { "vec-box", "vec-design", "vec-text", "vec-classes", "vec-done", "after-vec-text", "vec-twin", "vec-text-data", "vec-text-box", "sb-read", "p3-read" })
                        Check(Proof3DSteps.SwitchOf(vs, vm) == Proof3DSteps.SafeVector, "switch: " + vs + " (" + vm + ") turns the vector reading off");
                foreach (var picm in new[] { "sb-picture", "p3-picture" })
                    foreach (var ps in new[] { "pic-read", "after-pic-read", "sb-read", "p3-read" })
                        Check(Proof3DSteps.SwitchOf(ps, picm) == Proof3DSteps.SafeArt, "switch: " + ps + " (" + picm + ") turns the picture button off, not the vector reading");
                Check(Proof3DSteps.SwitchOf("vec-unit", "vec-auto") == Proof3DSteps.SafeVector && Proof3DSteps.SwitchOf("vec-read", "vec-user") == Proof3DSteps.SafeVector, "switch: the unit change and the stones' read round the vector reading turn it off");
                Check(Proof3DSteps.SwitchOf("something", "vec-auto") == Proof3DSteps.SafeVector, "switch: any marker of the vector method turns the vector reading off");
                Check(Proof3DSteps.IsUserMethod("vec-user") && !Proof3DSteps.IsUserMethod("vec-auto") && Proof3DSteps.IsUserMethod("sb-picture"), "switch: vec-user and a picture click are the user's own");
                var vtrip = Proof3DSteps.TripFor(Proof3DSteps.Format("vec-text", "main.front", "vec-auto", DateTime.UtcNow));
                Check(vtrip != null && vtrip.Value.Switch == Proof3DSteps.SafeVector && vtrip.Value.Marker.Step == "vec-text", "switch: a leftover vec-text marker trips the vector reading and names the step");
                var tripUser = Proof3DSteps.TripFor(Proof3DSteps.Format("export", "main.front", "sb-user", DateTime.UtcNow));
                Check(tripUser != null && tripUser.Value.Switch == Proof3DSteps.SafeArt, "switch: a leftover marker of the user's request trips the face pictures");
                var own = Proof3DSteps.Format("export", "main.front", "sb-user", DateTime.UtcNow);
                Check(Proof3DSteps.OwnMarker(own + "\r\n", own) && !Proof3DSteps.OwnMarker(own, null) && !Proof3DSteps.OwnMarker(null, own)
                      && !Proof3DSteps.OwnMarker(Proof3DSteps.Format("copy", "main.front", "sb-user", DateTime.UtcNow.AddSeconds(-5)), own),
                      "switch: a marker this process wrote itself is no crash, any other is");
                Check(Proof3DSteps.SwitchOf("something-new") == Proof3DSteps.SafeArt && Proof3DSteps.SwitchOf(null) == Proof3DSteps.SafeArt, "switch: an unknown step turns the old picture way off");
                var trip = Proof3DSteps.TripFor(Proof3DSteps.Format("mask-export", "main.back", "sb-user", DateTime.UtcNow));
                Check(trip != null && trip.Value.Switch == Proof3DSteps.SafeCarve && trip.Value.Marker.Face == "main.back", "switch: a leftover mask marker trips the carving");
                Check(Proof3DSteps.TripFor("") == null && Proof3DSteps.TripFor("junk") == null && Proof3DSteps.TripFor(null) == null, "switch: no marker or a garbled one trips nothing");
                // review 2026-12-09: two CorelDRAWs at once never trip each other's switches
                var other = Proof3DSteps.Format("after-export", "main.front", "sb-auto", DateTime.UtcNow, 4321);
                var pm = Proof3DSteps.Parse(other);
                Check(pm != null && pm.Pid == 4321 && pm.Step == "after-export" && Proof3DSteps.Parse(Proof3DSteps.Format("copy", "k", "m", DateTime.UtcNow))?.Pid == 0, "pid: written and read back (0 without one)");
                Check(Proof3DSteps.Parse("copy|x|y|2026-12-09T00:00:00Z|0") == null && Proof3DSteps.Parse("copy|x|y|2026-12-09T00:00:00Z|-3") == null, "pid: a bad process id is garbled");
                var live = Proof3DSteps.TripFor(other, 100, p => p == 4321, out var leave);
                Check(live == null && leave, "pid: the marker of another CorelDRAW still running is its live step: left alone");
                var dead = Proof3DSteps.TripFor(other, 100, p => false, out leave);
                Check(dead != null && !leave && dead.Value.Switch == Proof3DSteps.SafeArt, "pid: the marker of a CorelDRAW that is gone is a crash");
                var reused = Proof3DSteps.TripFor(other, 4321, p => true, out leave);
                Check(reused != null && !leave, "pid: this process's id on a line it did not write (an id come round again) is a crash");
            });

            Try("switches and notes", () =>
            {
                var on = Proof3DSteps.Switches.ToDictionary(s => s, s => true);
                var note = new Dictionary<string, string>();
                List<string> Now() => Proof3DSteps.NotesOf(s => on[s], s => note.TryGetValue(s, out var n) ? n : null);
                Check(Now().Count == 0, "notes: none while every switch is on");
                // a crash in a mask step: the carving switch off with its note
                on[Proof3DSteps.SafeCarve] = false; note[Proof3DSteps.SafeCarve] = Proof3DSteps.NoteOf(Proof3DSteps.SafeCarve);
                var n1 = Now();
                Check(n1.Count == 1 && n1[0].StartsWith("CorelDRAW closed while making the carved 3D picture last time, so carving is off on this PC.") && n1[0].Contains("Settings > Proofs"),
                      "notes: a tripped carving switch says so and where to turn it back on");
                // turned back on: no note, even with the old note still saved
                on[Proof3DSteps.SafeCarve] = true;
                Check(Now().Count == 0, "notes: a switch turned back on shows no note");
                // turned off by hand (no note saved): no note
                on[Proof3DSteps.SafeShadowPass] = false;
                Check(Now().Count == 0, "notes: a switch turned off by hand shows no note");
                Check(Proof3DSteps.Switches.Select(Proof3DSteps.NoteOf).Distinct().Count() == Proof3DSteps.Switches.Length, "notes: each switch has its own note");
                Check(Proof3DSteps.Switches.All(s => Proof3DSteps.NoteKey(s) != s && Proof3DSteps.NoteKey(s).StartsWith(s)), "notes: each note has its own key");
                var defs = Proof3DSteps.Settings().ToList();
                // owner, 2026-12-10: the old picture way's switch is no setting and has no note any more (its button is gone)
                on[Proof3DSteps.SafeShadowPass] = true; on[Proof3DSteps.SafeArt] = false; note[Proof3DSteps.SafeArt] = Proof3DSteps.NoteOf(Proof3DSteps.SafeArt);
                Check(Now().Count == 0 && defs.All(d => d.Key != Proof3DSteps.SafeArt), "notes: the old picture way's switch says nothing and is not a setting");
                Check(defs.Count == Proof3DSteps.Switches.Length - 1 && defs.All(d => Proof3DSteps.Switches.Contains(d.Key) && d.Section == "proofs" && d.Unit == "on/off" && d.Default == 1),
                      "settings: every switch is an on/off setting on the Proofs tab, on by default");
                Check(Proof3DSteps.Switches.All(ToolSettings.PerPcKeys.Contains), "settings: the switches are kept on this PC only");
                Check(Proof3DSteps.Switches.All(s => !s.StartsWith(Proof3DCarve.KeyPrefix)), "settings: no switch looks like a carving depth");
            });

            Try("run gate", () =>
            {
                string G(bool busy = false, bool exporting = false, bool running = false, bool events = true, bool typing = false, bool tool = false,
                    bool mouse = false, int edit = int.MaxValue, int link = int.MaxValue, bool user = false)
                    => Proof3DSteps.RunGate(busy, exporting, running, events, typing, tool, mouse, edit, link, user);
                Check(G() == null && G(user: true) == null, "gate: nothing at work runs");
                Check(G(busy: true) == "busy" && G(busy: true, user: true) == "busy", "gate: a face link or Shape Builder action waits, also for the user");
                Check(G(exporting: true) == "busy" && G(exporting: true, user: true) == "busy", "gate: never nested in another export");
                Check(G(running: true) == "busy" && G(running: true, user: true) == "busy", "gate: another DeepCarve tool at work waits");
                Check(G(events: false) == "busy" && G(events: false, user: true) == null, "gate: events off (a command group, Optimization) waits for an automatic refresh only");
                Check(G(events: false, running: true, user: true) == "busy" && G(events: false, exporting: true, user: true) == "busy", "gate: events off while something of ours works waits also for the user");
                Check(G(typing: true) == "typing" && G(typing: true, user: true) == "typing", "gate: text being typed waits, also for the user");
                Check(G(mouse: true) == "mouse" && G(mouse: true, user: true) == "mouse", "gate: a mouse button down waits, also for the user");
                Check(G(tool: true) == "tool" && G(tool: true, user: true) == null, "gate: the Text tool in hand waits only for an automatic refresh");
                Check(G(edit: 0) == "edit" && G(edit: Proof3DSteps.QuietMs - 1) == "edit" && G(edit: Proof3DSteps.QuietMs) == null, "gate: QuietMs after the last edit");
                Check(G(link: 0) == "link" && G(link: Proof3DSteps.LinkQuietMs - 1) == "link" && G(link: Proof3DSteps.LinkQuietMs) == null, "gate: LinkQuietMs after the last face link copy");
                // owner, 2026-12-09 ("it takes a little while for it to update"): about half a second of quiet, a little more after a link copy
                Check(Proof3DSteps.QuietMs <= 600 && Proof3DSteps.LinkQuietMs >= Proof3DSteps.QuietMs && Proof3DSteps.LinkQuietMs <= 1000, "gate: the quiet times are half a second after an edit, at most a second after a link copy");
                Check(Proof3DSteps.RetryMs("edit", 200, int.MaxValue) == Proof3DSteps.QuietMs - 200 && Proof3DSteps.RetryMs("link", int.MaxValue, 100) == Proof3DSteps.LinkQuietMs - 100
                      && Proof3DSteps.RetryMs("typing", 0, 0) == null && Proof3DSteps.RetryMs("edit", 9000, 0) == 0, "gate: the time left to wait is given for an edit or a link copy only");
                // owner, 2026-12-10: "placed N ms after ..." starts at the change that was seen, never at an edit minutes old
                Check(Proof3DSteps.SinceChange(1700, 1200) == 1700, "since change: an edit and the copy it led to: from the edit");
                Check(Proof3DSteps.SinceChange(900, int.MaxValue) == 900, "since change: an edit with no copy: from the edit");
                Check(Proof3DSteps.SinceChange(153469, 1100) == 1100, "since change: an old edit and a new copy (Link Drawing Now, Update): from the copy");
                Check(Proof3DSteps.SinceChange(int.MaxValue, 400) == 400, "since change: no edit yet: from the copy");
                Check(Proof3DSteps.SinceChange(int.MaxValue, int.MaxValue) == -1 && Proof3DSteps.SinceChange(206313, 190000) == -1, "since change: nothing recent: no time is given");
                Check(Proof3DSteps.SinceChange(1200, 0) == 1200 && Proof3DSteps.SinceChange(Proof3DSteps.ChangeSpanMs + 1, 0) == 0, "since change: the edit counts while it is within 5 s of the copy");
                Check(G(edit: 0, user: true) == null && G(link: 0, user: true) == null && G(edit: 0, link: 0, tool: true, user: true) == null,
                      "gate: the user's own Update or 3D switch is never held back by an edit, a link copy or the Text tool");
                // design 2026-12-09 (the crash came ~3 s after text was placed with the lettering tool): any tool but Pick, Zoom
                // or Pan in hand holds an automatic refresh back, never the user's own
                Check(Proof3DSteps.RunGate(false, false, false, true, false, false, false, int.MaxValue, int.MaxValue, false, true) == "tool"
                      && Proof3DSteps.RunGate(false, false, false, true, false, false, false, int.MaxValue, int.MaxValue, true, true) == null,
                      "gate: another tool in hand waits for an automatic refresh only");
                Check(Proof3DSteps.RunGate(false, false, false, true, true, false, false, int.MaxValue, int.MaxValue, false, true) == "typing"
                      && Proof3DSteps.RunGate(true, false, false, true, false, false, false, int.MaxValue, int.MaxValue, false, true) == "busy", "gate: busy and typing come before the tool");
                var T = typeof(global::Corel.Interop.VGCore.cdrTools);
                foreach (global::Corel.Interop.VGCore.cdrTools tl in Enum.GetValues(T))
                {
                    bool looks = tl == global::Corel.Interop.VGCore.cdrTools.cdrToolPick || tl == global::Corel.Interop.VGCore.cdrTools.cdrToolZoom || tl == global::Corel.Interop.VGCore.cdrTools.cdrToolPan;
                    Check(Proof3DSteps.LooksOnly(tl) == looks, "gate: tool " + tl + (looks ? " lets" : " holds back") + " an automatic refresh");
                }
                Check(G(busy: true, typing: true) == "busy" && G(typing: true, mouse: true) == "typing", "gate: busy first, then typing");
                Check(Proof3DSteps.Since(0) == int.MaxValue && Proof3DSteps.Since(Environment.TickCount) < 1000, "gate: never is long ago, now is now");
            });

            Try("a design with no size", () =>
            {
                foreach (var front in new[] { false, true })
                    foreach (var user in new[] { false, true })
                    {
                        var z = Proof3DArt.ZeroSizeAction("Front", front, user);
                        Check(z.Action == "skip", "zero size: skipped, never a page put in front (front=" + front + ", user=" + user + ")");
                        Check(z.Note == "The Front design could not be measured; click Update with its face page in front.", "zero size: the note says what to do");
                    }
                Check(Proof3DArt.ZeroSizeAction(null, false, false).Note.StartsWith("The face design"), "zero size: a face with no label");
            });

            Try("marker file (temp folder only)", () =>
            {
                var keep = Proof3DSteps.Folder;
                var dir = Path.Combine(Path.GetTempPath(), "dc-3dsteps-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Proof3DSteps.Folder = dir;
                    var file = Path.Combine(dir, Proof3DSteps.FileName);
                    Check(Proof3DSteps.ReadMarker() == null, "file: none at first");
                    Proof3DSteps.Mark("mask-curves", "main.front");
                    var t = Proof3DSteps.ReadMarker();
                    Check(t != null && Proof3DSteps.Parse(t)?.Step == "mask-curves", "file: the marker is on the disk before the step");
                    // crash review 2026-12-09 (0.1.5): after a step the marker says "after-" it (a crash between two steps
                    // is named and turns the general switch off), and it is this process's own while CorelDRAW lives
                    Proof3DSteps.Clear();
                    var after = Proof3DSteps.ReadMarker();
                    Check(Proof3DSteps.Parse(after)?.Step == "after-mask-curves" && Proof3DSteps.OwnMarker(after, Proof3DSteps.LastWritten), "file: after the step it says after-mask-curves, this process's own");
                    Check(Proof3DSteps.TripFor(after)?.Switch == Proof3DSteps.SafeArt, "file: a crash after a step (not in the mask) turns the old picture way off, not the carving");
                    int r = Proof3DSteps.Step("measure", "k", () => 7);
                    Check(r == 7 && Proof3DSteps.Parse(Proof3DSteps.ReadMarker())?.Step == "after-measure" && Proof3DSteps.OwnMarker(Proof3DSteps.ReadMarker(), Proof3DSteps.LastWritten), "file: a step that ends leaves after-measure, its own");
                    try { Proof3DSteps.Step("export", "k", () => { throw new InvalidOperationException("x"); }); } catch (InvalidOperationException) { }
                    Check(Proof3DSteps.Parse(Proof3DSteps.ReadMarker())?.Step == "after-export", "file: a step that throws leaves after-export (the process lived)");
                    Proof3DSteps.End();
                    Check(!File.Exists(file), "file: deleted at the end");
                    Proof3DSteps.Clear();
                    Check(Proof3DSteps.ReadMarker() == null, "file: nothing written after the end (no step marked)");
                    Check(Proof3DSteps.AfterStep("copy") == "after-copy" && Proof3DSteps.AfterStep("after-copy") == "after-copy" && Proof3DSteps.AfterStep(null) == null
                        && Proof3DSteps.AfterStep(new string('x', 60)).Length <= 40 && Proof3DSteps.Parse(Proof3DSteps.Format(Proof3DSteps.AfterStep("export-carved"), "k", "sb-user", DateTime.UtcNow)) != null,
                        "file: after- names are valid marker steps");
                    Check(Proof3DSteps.SwitchOf("after-mask-export", "sb-user") == Proof3DSteps.SafeArt && Proof3DSteps.SwitchOf("sb-marks", "sb-auto") == Proof3DSteps.SafeArt && Proof3DSteps.SwitchOf("sb-read", "sb-auto") == Proof3DSteps.SafeVector,
                        "file: between steps and the builder's face read turn the general switch off");
                    Check(!string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), Path.GetFullPath(keep ?? ".").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase), "file: the test never writes the real folder");
                }
                finally
                {
                    Proof3DSteps.Folder = keep;
                    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                }
            });

            return fails;
        }
    }
}
