using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// CrashGuard's rules, checked without CorelDRAW (tools\check-build.ps1 runs it: 'CrashGuardSelfTest' is in its list):
    /// the trail and running lines, the "closed unexpectedly" report, whose errors are DeepCarve's, the note once a minute,
    /// the action log lines, the page reloads, the Shape Builder's one-drawing-action-at-a-time list, and the trail file in a
    /// temp folder (never the real %LOCALAPPDATA% folder, never the real log).
    /// </summary>
    internal static class CrashGuardSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": threw " + ex.GetType().Name + ": " + ex.Message); } }

            var t0 = new DateTime(2026, 12, 9, 19, 40, 50, DateTimeKind.Utc);

            Try("trail line", () =>
            {
                var line = CrashGuard.TrailLine("shape builder", "faceArt", "running", t0);
                var t = CrashGuard.ParseTrail(line);
                Check(t != null && t.Where == "shape builder" && t.Action == "faceArt" && t.State == "running" && t.Utc == t0, "trail: read back as written");
                var odd = CrashGuard.TrailLine("a|b", "x|y\r\nz", "done", t0);
                Check(odd.Split('|').Length == 4 && CrashGuard.ParseTrail(odd) != null, "trail: | and line breaks in a name never break the line");
                Check(CrashGuard.ParseTrail(null) == null && CrashGuard.ParseTrail("") == null && CrashGuard.ParseTrail("a|b|c") == null
                    && CrashGuard.ParseTrail("a||done|" + t0.ToString("o")) == null && CrashGuard.ParseTrail("a|b|done|not a time") == null, "trail: garbled is null");
                Check(CrashGuard.Word(new string('x', 90)).Length == 40, "trail: a name is cut to 40");
                Check(CrashGuard.Word("me@example.test") == "meexample.test", "trail: only plain characters are kept");
            });

            Try("running flag", () =>
            {
                var r = CrashGuard.ParseRunning(CrashGuard.RunningLine(4321, t0));
                Check(r != null && r.Value.Pid == 4321 && r.Value.Utc == t0, "running: read back as written");
                Check(CrashGuard.ParseRunning(null) == null && CrashGuard.ParseRunning("x|y") == null && CrashGuard.ParseRunning("0|" + t0.ToString("o")) == null
                    && CrashGuard.ParseRunning("12") == null, "running: garbled is null");
            });

            Try("unclean report", () =>
            {
                var run = CrashGuard.RunningLine(100, t0);
                var trail = CrashGuard.TrailLine("shape builder", "insert", "running", t0.AddMinutes(5));
                Func<int, bool> gone = p => false, alive = p => true;
                Check(CrashGuard.UncleanReport(null, trail, 200, gone) == null, "report: no flag, no report (closed cleanly)");
                Check(CrashGuard.UncleanReport(run, trail, 100, gone) == null, "report: this process's own flag is no crash");
                Check(CrashGuard.UncleanReport(run, trail, 200, alive) == null, "report: another CorelDRAW still running is no crash");
                var rep = CrashGuard.UncleanReport(run, trail, 200, gone);
                Check(rep != null && rep.Contains("CorelDRAW closed unexpectedly") && rep.Contains("last DeepCarve action: shape builder insert (still running)"), "report: names the last action, still running: " + rep);
                var done = CrashGuard.UncleanReport(run, CrashGuard.TrailLine("3d proof", "faceArt", "done", t0.AddMinutes(1)), 200, gone);
                Check(done != null && done.Contains("3d proof faceArt (finished)"), "report: a finished last action says so: " + done);
                var older = CrashGuard.UncleanReport(run, CrashGuard.TrailLine("orders", "getOrder", "done", t0.AddHours(-3)), 200, gone);
                Check(older != null && older.Contains("none in that session"), "report: a trail from an older session is not that session's: " + older);
                var none = CrashGuard.UncleanReport(run, null, 200, gone);
                Check(none != null && none.Contains("none in that session"), "report: no trail at all");
                Check(CrashGuard.UncleanReport("garbled", trail, 200, gone) == null, "report: a garbled flag is no report");
            });

            Try("whose error", () =>
            {
                Exception Thrown(Action a) { try { a(); } catch (Exception ex) { return ex; } return null; }
                var ours = Thrown(() => CrashGuard.ParseRunning(null).Value.ToString());
                Check(ours != null && CrashGuard.IsOurs(ours), "whose: an error thrown in DeepCarve's code is DeepCarve's");
                Check(!CrashGuard.IsOurs(new InvalidOperationException("CorelDRAW's own")), "whose: an error with no DeepCarve frame is not");
                Check(CrashGuard.IsOurs(new InvalidOperationException("outer", ours)), "whose: an inner DeepCarve error counts");
                Check(!CrashGuard.IsOurs(null), "whose: none");
            });

            Try("note and log timing", () =>
            {
                Check(CrashGuard.NoteDue(false, 0, 5), "note: the first one shows");
                Check(!CrashGuard.NoteDue(true, 1000, 30000), "note: not again within a minute");
                Check(CrashGuard.NoteDue(true, 1000, 61001), "note: again after a minute");
                Check(CrashGuard.NoteDue(true, int.MaxValue - 10, unchecked(int.MaxValue + 60000)), "note: the tick count wrapping round");
                Check(CrashGuard.LogDue("faceArt", false, 0, 1), "log: the first faceArt is logged");
                Check(!CrashGuard.LogDue("faceArt", true, 1000, 5000), "log: the same action not again within 10 s");
                Check(CrashGuard.LogDue("faceArt", true, 1000, 11000), "log: again after 10 s");
                Check(!CrashGuard.LogDue("chunk", false, 0, 1) && !CrashGuard.LogDue("log", false, 0, 1), "log: chunks and the page's log lines never");
            });

            Try("error lines limited", () =>
            {
                var seen = new CrashGuard.ErrorSeen();
                var levels = new List<int>(); int skipped, total = 0;
                for (int i = 0; i < 8; i++) { levels.Add(CrashGuard.ErrorLogLevel(seen, 1000 + i * 100, out skipped)); total += skipped; }
                Check(levels.Take(3).All(l => l == 2) && levels.Skip(3).Take(2).All(l => l == 1) && levels.Skip(5).All(l => l == 0) && total == 0,
                    "errors: the stack 3 times, then the first line, at most 5 a minute: " + string.Join(",", levels));
                var next = CrashGuard.ErrorLogLevel(seen, 1000 + 61000, out skipped);
                Check(next == 1 && skipped == 3, "errors: a new minute says how many were left out (" + skipped + ") and logs again");
                Exception Thrown(Action a) { try { a(); } catch (Exception ex) { return ex; } return null; }
                var a1 = Thrown(() => CrashGuard.ParseRunning(null).Value.ToString());
                var a2 = Thrown(() => CrashGuard.ParseRunning(null).Value.ToString());
                Check(CrashGuard.ErrorKey(a1) == CrashGuard.ErrorKey(a2) && CrashGuard.ErrorKey(a1) != CrashGuard.ErrorKey(new ArgumentException("x")), "errors: the same error has the same key");
                Check(CrashGuard.RedrawNow(0, false, false, false) && !CrashGuard.RedrawNow(1, false, false, false) && !CrashGuard.RedrawNow(0, true, false, false)
                    && !CrashGuard.RedrawNow(0, false, true, false) && !CrashGuard.RedrawNow(0, false, false, true), "errors: events back on only when nothing of DeepCarve is running");
                var keep = CrashGuard.ErrorLogTo; var lines = new List<string>();
                try
                {
                    CrashGuard.ErrorLogTo = s => lines.Add(s);
                    var boom = new InvalidOperationException("selftest repeat " + Guid.NewGuid().ToString("N"));
                    for (int i = 0; i < 50; i++) CrashGuard.LogError("selftest: ", boom);
                    Check(lines.Count <= CrashGuard.ErrorsPerMinute, "errors: 50 of the same error write at most 5 lines (" + lines.Count + ")");
                }
                finally { CrashGuard.ErrorLogTo = keep; }
            });

            Try("page reloads", () =>
            {
                Check(CrashGuard.ReloadFor("RenderProcessExited") && !CrashGuard.ReloadFor("BrowserProcessExited") && !CrashGuard.ReloadFor("RenderProcessUnresponsive")
                    && !CrashGuard.ReloadFor("FrameRenderProcessExited") && !CrashGuard.ReloadFor(null), "reload: only for the page's render process ending");
                Check(CrashGuard.ReloadAllowed(new List<int>(), 0), "reload: the first");
                Check(!CrashGuard.ReloadAllowed(new List<int> { 1000, 2000, 3000 }, 4000), "reload: not a 4th within 5 minutes");
                Check(CrashGuard.ReloadAllowed(new List<int> { 1000, 2000, 3000 }, 1000 + 5 * 60 * 1000 + 1), "reload: allowed again later");
            });

            Try("shape builder drawing actions", () =>
            {
                foreach (var a in new[] { "insert", "faceArt", "linkFaces", "facesToPages", "export3d", "readSelection", "project.read", "project.forget", "change.compare" })
                    Check(ShapeBuilder.SbHost.TouchesDrawing(a), "drawing: " + a + " is one at a time");
                foreach (var a in new[] { "hello", "log", "chunk", "sizes", "fills", "granites", "store.list", "quote.send", "quote.state", "pricing", "facePages", "change.open" })
                    Check(!ShapeBuilder.SbHost.TouchesDrawing(a), "drawing: " + a + " may run beside another");
            });

            Try("band pictures", () =>
            {
                Check(ShapeBuilder.SbDraw.BandPictureFits(36, 1), "band: a 1\" margin along a base gets its picture");
                Check(!ShapeBuilder.SbDraw.BandPictureFits(36, 0.01) && !ShapeBuilder.SbDraw.BandPictureFits(0.02, 4), "band: a sliver shows its finish shade");
                Check(!ShapeBuilder.SbDraw.BandPictureFits(double.NaN, 1), "band: no size, no picture");
            });

            Try("trail file (temp folder only)", () =>
            {
                var keepFolder = CrashGuard.Folder; var keepLog = CrashGuard.LogTo;
                var dir = Path.Combine(Path.GetTempPath(), "dc-crashguard-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                var logged = new List<string>();
                try
                {
                    CrashGuard.Folder = dir;
                    CrashGuard.LogTo = s => logged.Add(s);
                    var file = Path.Combine(dir, CrashGuard.TrailFileOf(CrashGuard.MyPid));
                    Check(CrashGuard.TrailFileOf(12) != CrashGuard.TrailFileOf(13) && CrashGuard.RunningFileOf(12) != CrashGuard.RunningFileOf(13), "file: one trail and one running flag per CorelDRAW");
                    var first = CrashGuard.Begin("selftest", "insert");
                    var t = CrashGuard.ParseTrail(File.ReadAllText(file));
                    Check(t != null && t.Action == "insert" && t.State == "running", "file: running before the action");
                    Check(CrashGuard.OpenActions == 1, "file: one action open");
                    var second = CrashGuard.Begin("selftest", "sizes");
                    first.Dispose();
                    t = CrashGuard.ParseTrail(File.ReadAllText(file));
                    Check(t != null && t.Action == "sizes" && t.State == "running", "file: an older action ending does not hide the one running now");
                    second.Dispose();
                    t = CrashGuard.ParseTrail(File.ReadAllText(file));
                    Check(t != null && t.Action == "sizes" && t.State == "done", "file: done after it");
                    // review 2026-12-09: an inner (or refused) action ending puts the outer one, still running, back
                    var outer = CrashGuard.Begin("selftest", "insert");
                    var inner = CrashGuard.Begin("selftest", "linkFaces");
                    inner.Dispose();
                    t = CrashGuard.ParseTrail(File.ReadAllText(file));
                    Check(t != null && t.Action == "insert" && t.State == "running", "file: an inner action ending shows the outer one running again");
                    outer.Dispose();
                    t = CrashGuard.ParseTrail(File.ReadAllText(file));
                    Check(t != null && t.Action == "insert" && t.State == "done" && CrashGuard.OpenActions == 0, "file: the outer one done after it");
                    // the page's log lines and file chunks are no actions: nothing written, nothing logged
                    var chunk = CrashGuard.Begin("selftest", "chunk");
                    var log = CrashGuard.Begin("selftest", "log");
                    t = CrashGuard.ParseTrail(File.ReadAllText(file));
                    Check(chunk == null && log == null && t != null && t.Action == "insert" && t.State == "done", "file: chunks and log lines never touch the trail");
                    Check(logged.Count(l => l == "action: selftest insert") == 1 && logged.Count(l => l == "action: selftest sizes") == 1
                        && !logged.Any(l => l.Contains("chunk")), "file: one log line per action, none for chunks: " + string.Join(" / ", logged));
                    Check(CrashGuard.Begin("selftest", "") == null, "file: no action, nothing written");
                    Check(!string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), Path.GetFullPath(keepFolder ?? ".").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase), "file: the test never writes the real folder");
                }
                finally
                {
                    CrashGuard.Folder = keepFolder; CrashGuard.LogTo = keepLog;
                    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                }
            });

            return fails;
        }
    }
}
