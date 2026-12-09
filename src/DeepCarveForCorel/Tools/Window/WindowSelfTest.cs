using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The DeepCarve window's pure rules, checked without CorelDRAW (build plan 7.1). tools\check-build.ps1 runs it with
    /// the other self-tests. Reads no settings and no files.
    /// </summary>
    internal static class WindowSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.Message); } }

            Try("classify", () => Classify(Check));
            Try("footer", () => Footer(Check));
            Try("units", () => Units(Check));
            Try("anchor", () => Anchor(Check));
            Try("keep proportions", () => KeepProportions(Check));
            Try("styles", () => Styles(Check));
            Try("presets", () => Presets(Check));
            Try("coalescer", () => Coalescer(Check));
            Try("stale guard", () =>
            {
                Check(WindowSeq.Stale(40, 41), "an older seq is refused");
                Check(!WindowSeq.Stale(41, 41), "an equal seq is accepted");
                Check(!WindowSeq.Stale(null, 41), "a call without seq is not stale");
            });
            Try("allow-list", () => Allow(Check));
            Try("node steps", () => NodeSteps(Check));
            Try("messages", () => Messages(Check));
            Try("status words", () => Status(Check));
            Try("letter count", () => Counts(Check));
            Try("contour", () => Contour(Check));
            Try("settings", () => Settings(Check));
            Try("page names", () => Contract(Check));
            Try("floating place", () =>
            {
                // the floating window's remembered place (WindowFloat; never shown here, nothing is saved)
                var p = WindowFloat.ParsePlace(WindowFloat.FormatPlace(-1200, 40, 340, 640));
                Check(p != null && p[0] == -1200 && p[1] == 40 && p[2] == 340 && p[3] == 640, "a place on a screen left of the main one comes back the same");
                Check(WindowFloat.ParsePlace(null) == null && WindowFloat.ParsePlace("") == null, "no place: none");
                Check(WindowFloat.ParsePlace("1,2,3") == null && WindowFloat.ParsePlace("a,b,c,d") == null, "a broken place is not used");
                Check(WindowFloat.ParsePlace("10,10,20,20") == null && WindowFloat.FormatPlace(0, 0, 20, 640) == null, "a place too small for a window is not used");
                Check(WindowFloat.TitleOnScreen(100, 100, 340, 0, 0, 1920, 1040), "a window on the screen is on screen");
                Check(!WindowFloat.TitleOnScreen(2000, 100, 340, 0, 0, 1920, 1040), "a window right of the screen is not");
                Check(!WindowFloat.TitleOnScreen(1880, 100, 340, 0, 0, 1920, 1040), "a window with only 40 px of title on the screen is not");
                Check(!WindowFloat.TitleOnScreen(100, -30, 340, 0, 0, 1920, 1040), "a title bar above the screen is not");
                Check(!WindowFloat.TitleOnScreen(100, 1030, 340, 0, 0, 1920, 1040), "a title bar below the work area is not");
                var f = WindowFloat.FitPlace(1500, 100, 340, 1400, 0, 0, 1920, 1040);
                Check(f[0] == 1500 && f[1] == 0 && f[2] == 340 && f[3] == 1040, "a height kept from a taller screen fits this one, bottom edge showing");
                f = WindowFloat.FitPlace(1700, 100, 340, 640, 0, 0, 1920, 1040);
                Check(f[0] == 1580 && f[1] == 100 && f[2] == 340 && f[3] == 640, "a window past the right edge is moved in");
                f = WindowFloat.FitPlace(100, 100, 340, 640, 0, 0, 1920, 1040);
                Check(f[0] == 100 && f[1] == 100 && f[2] == 340 && f[3] == 640, "a window that fits is not changed");
            });
            Try("tool ids", () =>
            {
                // every tool the window runs still exists and is on a menu (catches a toolbar rename or removal)
                foreach (var id in WindowAllow.RunIds)
                {
                    var t = ToolCatalog.Find(id);
                    Check(t != null, "tool " + id + " exists");
                    Check(t == null || t.Group != null, "tool " + id + " is not hidden");
                }
            });
            return fails;
        }

        private static void Contract(Action<bool, string> check)
        {
            foreach (var f in WindowContract.PageFields)
            {
                var host = WindowContract.Field(f, "h");
                check(WindowAllow.IsSetField(host), "page field " + f + " has a host field (" + host + ")");
            }
            check(WindowContract.Field("size.flip", "v") == "size.flipV" && WindowContract.Field("size.flip", "h") == "size.flipH", "size.flip h / v");
            check(WindowContract.NeverKeep("piece.width") && !WindowContract.NeverKeep("size.w"), "a piece's own Width box never keeps proportions");
            check(WindowContract.RememberKey("panel-lock") == "panelLock" && WindowContract.RememberKey("open-groups") == "openGroups" && WindowContract.RememberKey("keep") == "keep", "remembered keys");
            foreach (var p in WindowContract.PanelStyles)
                check(WindowContract.PanelStyleType(WindowContract.PanelStyleLabel(p.Type)) == p.Type, "panel style " + p.Type + " round-trips");
            check(WindowContract.PanelStyleType("Fancy") == null, "an unknown panel style is refused");
            check(WindowKinds.Tabs(WindowKinds.Lines)[0] == "stroke" && WindowKinds.TabFor(WindowKinds.Lines, "outline") == "stroke", "lines open on Stroke (an old remembered Outline tab too)");
            check(WindowContract.FillWords(82.4, null) == "the lettering fills 82% of the width" && WindowContract.FillWords(null, 10) == null, "proportions words");
            check(WindowContract.SmallestTitle("V sunk", 0.75) == "Smallest size for V sunk: 0.75 in", "smallest size title: " + WindowContract.SmallestTitle("V sunk", 0.75));
            var counts = WindowContract.CountsForPage(WindowCounts.Summarize(new[] { new KeyValuePair<string, int>("family", 6) }, null));
            check(counts.Count == 3 && counts.ContainsKey("family") && counts.ContainsKey("names") && counts.ContainsKey("epitaph"), "letter count by role for the page");
            var k1 = WindowContract.SelectionKey("text", "1", new[] { 5, 7 });
            check(k1 == WindowContract.SelectionKey("text", "1", new[] { 5, 7 }) && k1 != WindowContract.SelectionKey("text", "1", new[] { 5, 8 }), "selection keys");
            check(WindowContract.SelectionKey("lines", "1", Enumerable.Range(0, 500)).Length < 400, "a big selection gives a short key");

            var book = new WindowSeqBook();
            book.Add(40, "a"); book.Add(41, "a");
            check(!book.Stale(40), "same shapes, newer values: an edit for the older view still lands");
            book.Add(42, "b");
            check(book.Stale(41), "other shapes now: the edit is refused");
            check(!book.Stale(42) && !book.Stale(null), "the newest view and calls without seq are fine");
            check(book.Stale(1), "an unknown old view is refused");
            for (int i = 100; i < 100 + WindowSeqBook.Keep + 10; i++) book.Add(i, "c");
            check(book.Stale(42) && !book.Stale(150), "old views are forgotten, newer ones kept");

            // the live check: the edit for the newest view, but another shape was clicked and no view has come for it yet
            var live = new WindowSeqBook();
            live.Add(7, "text|d|5"); live.AddShapes(7, "|d|5");
            check(!live.StaleLive(7, "|d|5"), "same shapes selected now: the edit lands");
            check(live.StaleLive(7, "|d|9"), "edit for seq 7, the live selection differs, no newer view yet: refused");
            check(!live.StaleLive(null, "|d|9"), "a call without seq is not checked");
            live.Add(8, "text|d|5"); live.AddShapes(8, "|d|5");
            check(!live.StaleLive(7, "|d|5"), "an older view of the same shapes still lands");
            check(live.StaleLive(7, "|d|9") && live.StaleLive(8, "|d|9"), "and is refused when other shapes are selected now");
        }

        private static ShapeFacts F(string type, bool piece = false, bool panel = false, bool lettering = false, string holds = null, int letters = 0) =>
            new ShapeFacts { Type = type, Piece = piece, Panel = panel, Lettering = lettering, Holds = holds, Letters = letters };

        private static void Classify(Action<bool, string> check)
        {
            string C(params ShapeFacts[] f) => WindowKinds.Classify(true, f.Length, f);
            check(WindowKinds.Classify(true, 0, new ShapeFacts[0]) == WindowKinds.None, "empty -> none");
            check(WindowKinds.Classify(false, 3, new[] { F("curve") }) == WindowKinds.NoDoc, "no document -> nodoc");
            check(C(F("rect", piece: true)) == WindowKinds.Piece, "1 piece -> piece");
            check(C(F("rect", piece: true), F("curve", piece: true)) == WindowKinds.Piece, "2 pieces -> piece");
            check(C(F("rect", piece: true), F("text")) == WindowKinds.Mixed, "piece + text -> mixed");
            check(C(F("curve", panel: true), F("text")) == WindowKinds.Panel, "panel + its lettering -> panel");
            check(C(F("curve", panel: true)) == WindowKinds.Panel, "panel-tagged curve -> panel");
            check(C(F("text")) == WindowKinds.Text, "text -> text");
            check(C(F("curve", lettering: true), F("text")) == WindowKinds.Text, "curves with a role tag -> text");
            check(C(F("curve"), F("ellipse")) == WindowKinds.Lines, "plain curves -> lines");
            check(C(F("group", holds: "piece")) == WindowKinds.Piece, "group of pieces -> piece");
            var mixedGroup = new[] { F("group", holds: "mixed") };
            check(C(mixedGroup) == WindowKinds.Lines && WindowKinds.UngroupFirst(mixedGroup), "mixed group -> lines, nodes grayed");
            check(C(F("bitmap")) == WindowKinds.Mixed, "bitmap -> mixed");
            check(C(F("curve"), F("text")) == WindowKinds.Mixed, "plain curve + text -> mixed");
            check(WindowKinds.Classify(true, 201, new[] { F("curve") }) == WindowKinds.Many, "201 shapes -> many");
            check(WindowKinds.Classify(true, 200, Enumerable.Range(0, 200).Select(i => F("curve")).ToList()) == WindowKinds.Lines, "200 shapes are not many");
            check(C(F("rect", piece: true, panel: true)) == WindowKinds.Piece, "a shape tagged both piece and panel -> piece");
            // emblem plan 5.2 and 11.6 (round 4, 2026-12-09): the Emblem part
            var emb = new ShapeFacts { Type = "group", Holds = "lines", Emblem = true };
            var piece = new ShapeFacts { Type = "group", Holds = "mixed", Emblem = true, EmblemPiece = true };
            check(C(emb) == WindowKinds.Emblem, "a marked emblem group -> emblem");
            check(C(emb, new ShapeFacts { Type = "ellipse", Emblem = true }) == WindowKinds.Emblem, "two emblems -> emblem");
            check(C(emb, F("curve", panel: true)) == WindowKinds.Emblem, "emblem + panel -> emblem");
            check(C(F("curve", panel: true), F("rect", panel: true)) == WindowKinds.Panel, "two panels -> panel (with an Emblem tab)");
            check(C(emb, F("text")) == WindowKinds.Mixed && C(emb, F("curve")) == WindowKinds.Mixed, "emblem + text or a plain line -> mixed");
            check(C(piece) == WindowKinds.Emblem, "a compounded piece -> emblem");
            // review 2026-12-09: a hand-drawn panel marked as an emblem keeps its Panel part; a loose made part is not a piece
            check(C(new ShapeFacts { Type = "curve", Panel = true, Emblem = true }) == WindowKinds.Panel, "a panel marked as an emblem -> panel");
            var loosePart = new ShapeFacts { Type = "curve", Emblem = true, EmblemLoose = true };
            check(C(loosePart) == WindowKinds.Emblem && WindowKinds.Foot(WindowKinds.Emblem, 1, new[] { loosePart }) == "1 part of a compounded piece",
                  "loose part footer: " + WindowKinds.Foot(WindowKinds.Emblem, 1, new[] { loosePart }));
            check(C(new ShapeFacts { Type = "rect", Piece = true, Emblem = true }) == WindowKinds.Piece, "a granite piece wins over an emblem mark");
            check(WindowKinds.Tabs(WindowKinds.Emblem)[0] == "emblem" && WindowKinds.Tabs(WindowKinds.Panel).Contains("emblem"), "emblem tabs, and the Emblem tab of a panel");
            check(WindowKinds.All.Contains(WindowKinds.Emblem), "the emblem kind is known");
            check(WindowKinds.TabFor(WindowKinds.Text, "cut") == "cut" && WindowKinds.TabFor(WindowKinds.Text, "granite") == "font", "remembered tab only when the view has it");
        }

        private static void Footer(Action<bool, string> check)
        {
            var mixed = new[] { F("curve"), F("ellipse"), F("rect"), F("text"), F("text") };
            check(WindowKinds.Foot(WindowKinds.Mixed, 5, mixed) == "Mixed: 3 shapes, 2 text", "mixed footer: " + WindowKinds.Foot(WindowKinds.Mixed, 5, mixed));
            check(WindowKinds.Foot(WindowKinds.Text, 1, new[] { F("text", letters: 6) }) == "1 text object · 6 letters", "text footer");
            check(WindowKinds.Foot(WindowKinds.Text, 2, new[] { F("text", letters: 1), F("text", letters: 0) }) == "2 text objects · 1 letter", "text footer plural and singular");
            check(WindowKinds.Changed(2, 3) == "2 of 3 changed" && WindowKinds.Changed(3, 3) == "", "2 of 3 changed");
            check(WindowKinds.Foot(WindowKinds.Piece, 1, null) == "1 granite piece" && WindowKinds.Foot(WindowKinds.Piece, 2, null) == "2 granite pieces", "piece footer");
            check(WindowKinds.Foot(WindowKinds.Many, 1240, null) == "Many shapes: 1,240", "many footer");
            check(WindowKinds.Foot(WindowKinds.Mixed, 1, new[] { F("bitmap") }) == "Mixed: 1 picture", "picture footer");
            var two = new[] { new ShapeFacts { Type = "group", Emblem = true }, new ShapeFacts { Type = "curve", Emblem = true }, F("curve", panel: true) };
            check(WindowKinds.Foot(WindowKinds.Emblem, 3, two) == "2 emblems · 1 panel", "emblem footer: " + WindowKinds.Foot(WindowKinds.Emblem, 3, two));
            check(WindowKinds.Foot(WindowKinds.Emblem, 1, new[] { new ShapeFacts { Type = "group", Emblem = true, EmblemPiece = true } }) == "1 compounded piece", "compounded piece footer");
            check(WindowKinds.Foot(WindowKinds.Mixed, 2, new[] { new ShapeFacts { Type = "group", Emblem = true }, F("text") }) == "Mixed: 1 text, 1 emblem", "emblem + text footer: " + WindowKinds.Foot(WindowKinds.Mixed, 2, new[] { new ShapeFacts { Type = "group", Emblem = true }, F("text") }));
        }

        private static void Units(Action<bool, string> check)
        {
            double P(string t, string u = WindowUnits.Inch) => WindowUnits.TryParse(t, u, out var v, out _) ? v : double.NaN;
            bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;
            check(Near(P("1.5"), 1.5), "1.5");
            check(Near(P(".5"), 0.5), ".5");
            check(Near(P(" 12 "), 12), "12 with spaces");
            check(Near(P("1.5\""), 1.5), "1.5\"");
            check(Near(P("-0.015"), -0.015), "-0.015");
            check(Near(P("90%", WindowUnits.Percent), 90), "90%");
            check(Near(P("12°", WindowUnits.Degree), 12), "12°");
            check(Near(P("12 deg", WindowUnits.Degree), 12), "12 deg");
            check(Near(P("12 pt", WindowUnits.Point), 12), "12 pt");
            // owner, Q4 / B36: whole numbers and decimals only, one plain message for anything else
            foreach (var bad in new[] { "1 1/2", "1-1/2", "3/4", "3 in", "38.1 mm", "2.54cm", "1,5", "3'6\"", "2 ft", "12 pt", "1/0", "abc", "" })
                check(!WindowUnits.TryParse(bad, WindowUnits.Inch, out _, out var e) && e == LengthText.Refusal, "\"" + bad + "\" is refused with \"" + LengthText.Refusal + "\"");
            check(!WindowUnits.TryParse("1 1/2", WindowUnits.Percent, out _, out _) && !WindowUnits.TryParse("90\"", WindowUnits.Percent, out _, out _), "percent: no fractions, no inch mark");
            check(WindowUnits.Check(600, 0.01, 500, "width", WindowUnits.Inch) == "Type a width between 0.01 and 500 in.", "range error in inches: " + WindowUnits.Check(600, 0.01, 500, "width", WindowUnits.Inch));
            check(WindowUnits.Check(36.5, 0.01, 500, "width", WindowUnits.Inch) == null, "in range");
            check(WindowUnits.Format(36.5, WindowUnits.Inch) == "36.5" && WindowUnits.Format(1.23456, WindowUnits.Inch) == "1.235", "inches: 3 decimals");
            check(WindowUnits.Format(89.6, WindowUnits.Percent) == "90", "percent: 0 decimals");
            check(WindowUnits.Format(12.04, WindowUnits.Degree) == "12.0", "degrees: 1 decimal");
            check(WindowUnits.Json(double.NaN) == null && WindowUnits.Json(double.PositiveInfinity) == null, "no NaN in JSON");
            var ws = WindowUnits.WidthAndSlant(1, 0, 0, 1);
            check(Near(ws.WidthPct, 100) && Near(ws.Slant, 0), "plain text is 100 % and 0°");
            ws = WindowUnits.WidthAndSlant(0.8, 0, 0, 1);
            check(Near(ws.WidthPct, 80), "80 % width");
        }

        private static void Anchor(Action<bool, string> check)
        {
            var refs = Enumerable.Range(0, 9).Select(i => WindowUnits.ToRef(i)).ToList();
            for (int i = 0; i < 9; i++) check(refs.IndexOf(WindowUnits.ToRef(i)) == i, "anchor cell " + i + " round-trips");
            check(WindowUnits.ToRef(0) == cdrReferencePoint.cdrTopLeft && WindowUnits.ToRef(8) == cdrReferencePoint.cdrBottomRight && WindowUnits.ToRef(4) == cdrReferencePoint.cdrCenter, "corner cells");
            check(WindowUnits.ToRef(0, panel: true) == cdrReferencePoint.cdrCenter, "panels size from the middle");
            var a = WindowUnits.AnchorOf(7, 2, 0, 8, 4);
            check(Math.Abs(a.X - 6) < 1e-9 && Math.Abs(a.Y) < 1e-9, "bottom middle of a box");
            a = WindowUnits.AnchorOf(0, 2, 0, 8, 4);
            check(Math.Abs(a.X - 2) < 1e-9 && Math.Abs(a.Y - 4) < 1e-9, "top left of a box");
        }

        private static void KeepProportions(Action<bool, string> check)
        {
            var k = WindowUnits.Keep(10, 5, 20, null, true);
            check(Math.Abs(k.W - 20) < 1e-9 && Math.Abs(k.H - 10) < 1e-9, "locked: a new W scales H");
            k = WindowUnits.Keep(10, 5, 20, null, false);
            check(Math.Abs(k.H - 5) < 1e-9, "unlocked: H stays");
            k = WindowUnits.Keep(10, 5, null, 10, true);
            check(Math.Abs(k.W - 20) < 1e-9, "locked: a new H scales W");
        }

        private static void Styles(Action<bool, string> check)
        {
            check(WindowUnits.TryStyle("Demi Bold Italic", out var s) && s == cdrFontStyle.cdrSemiBoldItalicFontStyle, "Demi Bold Italic");
            check(WindowUnits.TryStyle("Extra Black", out s) && s == cdrFontStyle.cdrHeavyFontStyle, "Extra Black");
            check(WindowUnits.TryStyle("Book", out s) && s == cdrFontStyle.cdrNormalFontStyle, "Book");
            check(WindowUnits.TryStyle("Regular", out s) && s == cdrFontStyle.cdrNormalFontStyle, "Regular");
            check(WindowUnits.TryStyle("Bold Italic", out s) && s == cdrFontStyle.cdrBoldItalicFontStyle, "Bold Italic");
            check(WindowUnits.TryStyle("Italic", out s) && s == cdrFontStyle.cdrItalicFontStyle, "Italic");
            check(!WindowUnits.TryStyle("Swash Fancy", out _), "an unknown style is reported, not set to Normal");
            check(WindowUnits.NameIn(new[] { "Roman", "Bold" }, cdrFontStyle.cdrNormalFontStyle) == "Roman", "the font's own style name is shown");
        }

        private static void Presets(Action<bool, string> check)
        {
            var p = WindowUnits.ParsePreset("Shop proof 11 x 8.5 in");
            check(p != null && Math.Abs(p.W - 11) < 1e-9 && Math.Abs(p.H - 8.5) < 1e-9 && !p.Fit, "Shop proof parses to 11 x 8.5");
            check(WindowUnits.ParsePreset("Fit page to artwork")?.Fit == true, "the Fit entry is recognized");
            check(WindowUnits.ParsePreset("no size here") == null, "a bad row is skipped");
            var list = WindowUnits.Presets(new[] { "Shop proof 11 x 8.5 in", "rubbish", "Fit page to artwork" });
            check(list.Count == 2, "bad rows are left out of the list");
            check(WindowUnits.MatchPreset(list, 11, 8.5) == "Shop proof 11 x 8.5 in", "11 x 8.5 matches the preset");
            check(WindowUnits.MatchPreset(list, 8.5, 11) == "Shop proof 11 x 8.5 in", "the preset matches either way round");
            check(WindowUnits.MatchPreset(list, 11, 8.4) == WindowUnits.Custom, "11 x 8.4 shows Custom");
            check(WindowSettings.PresetRows(null).Count == 4 && WindowSettings.PresetRows("A 1 x 2 in; B 3 x 4 in").Count == 2, "preset rows split on semicolons");
        }

        private sealed class FakeClock : IWindowClock { public double NowMs { get; set; } }

        private static void Coalescer(Action<bool, string> check)
        {
            // 500 events in 2 s (one every 4 ms), the timer ticking every 10 ms: 10 or fewer refreshes, and the last one comes
            var clock = new FakeClock();
            var c = new WindowCoalescer(clock);
            int refreshes = 0;
            double lastEvent = 0, lastRefresh = -1;
            for (int ms = 0; ms <= 3000; ms++)
            {
                clock.NowMs = ms;
                if (ms < 2000 && ms % 4 == 0) { c.Event(); lastEvent = ms; }
                if (ms % 10 == 0 && c.Tick()) { refreshes++; lastRefresh = ms; }
            }
            check(refreshes > 0 && refreshes <= 10, "500 events give 10 or fewer refreshes (" + refreshes + ")");
            check(lastRefresh >= lastEvent, "the last refresh comes after the last event");

            // hidden: no refresh; one when shown
            clock.NowMs = 0; c = new WindowCoalescer(clock) { Hidden = true };
            c.Event(); clock.NowMs = 500;
            check(!c.Tick(), "no refresh while hidden");
            c.Shown();
            check(c.Tick(), "one refresh when shown again");
            check(!c.Tick(), "only one");

            // a DeepCarve tool running: wait
            clock.NowMs = 0; c = new WindowCoalescer(clock) { Running = true };
            c.Event(); clock.NowMs = 1000;
            check(!c.Tick(), "nothing refreshes while a tool runs");
            c.Running = false;
            check(c.Tick(), "the refresh comes when the tool is done");

            // echo: the window's own change refreshes once; events in the next 150 ms are ignored
            clock.NowMs = 0; c = new WindowCoalescer(clock);
            c.BeginOwn(); c.Event(); c.EndOwn();
            check(c.Tick(), "one refresh after the window's own change");
            clock.NowMs = 100; c.Event(); clock.NowMs = 120;
            check(!c.Tick(), "an event within 150 ms waits (it may be the echo)");
            clock.NowMs = 150;
            check(c.Tick(), "it is not dropped: the refresh comes when the 150 ms are over (a new selection is never lost)");
            check(!c.Tick(), "only once");
            clock.NowMs = 700; c.Event(); clock.NowMs = 900;
            check(c.Tick(), "an event after 150 ms is news");

            // closing: nothing read for 300 ms
            clock.NowMs = 0; c = new WindowCoalescer(clock);
            c.Closing(); clock.NowMs = 200;
            check(!c.Tick(), "no read within 300 ms of a close");
            clock.NowMs = 350;
            check(c.Tick(), "read after 300 ms");
        }

        private static void Allow(Action<bool, string> check)
        {
            check(!WindowAllow.IsRun("lines.bolder") && !WindowAllow.IsRun("lines.thinner"), "lines.bolder and lines.thinner are refused");
            check(!WindowAllow.RunIds.Any(i => i.StartsWith("fills.finish-", StringComparison.Ordinal)), "no fills.finish-* id is used");
            check(!WindowAllow.IsRun("fills.finish-polish"), "fills.finish-* is refused");
            check(WindowAllow.IsRun("plot.proof") && WindowAllow.IsRun("lines.contour"), "plot.proof and lines.contour may run");
            check(WindowAllow.RunIds.Distinct().Count() == WindowAllow.RunIds.Length, "no id listed twice");
            check(WindowAllow.IsPanelAction("fills", "apply") && !WindowAllow.IsPanelAction("fills", "forget") && !WindowAllow.IsPanelAction("plot", "run"), "panel actions");
            check(WindowAllow.RememberOnly.All(WindowAllow.IsSetField), "every remember-only field is a set field");
            check(WindowAllow.AnyTime.All(f => WindowAllow.RememberOnly.Contains(f)), "every any-time field is remember-only (never changes the drawing)");
            check(WindowAllow.IsAnyTime(WindowContract.Field("contour.holes", null)) && WindowAllow.IsAnyTime(WindowContract.Field("gaps.across", null))
                && WindowAllow.IsAnyTime(WindowContract.Field("panel.margin.ends", null)) && !WindowAllow.IsAnyTime(WindowContract.Field("panel.lines.hard", null))
                && !WindowAllow.IsAnyTime("text.font"), "any-time fields by their page names");
            check(WindowAllow.ThisPcOnly.All(WindowAllow.IsAnyTime), "every this-PC-only field is an any-time field");
            check(!WindowAllow.IsThisPcOnly("panel.marginEnds") && !WindowAllow.IsThisPcOnly("panel.marginTopBottom") && !WindowAllow.IsThisPcOnly("piece.snap")
                && WindowAllow.IsThisPcOnly(WindowContract.Field("gaps.down", null)), "the shop's margins and Snap together still need the subscription");
            // (the Sandblast sunk checks are in EngravingTypes' own self-test)
        }

        private static void NodeSteps(Action<bool, string> check)
        {
            check(WindowQuiet.NodeUndo("join") == "DeepCarve: Join" && WindowQuiet.NodeUndo("break") == "DeepCarve: Break", "Join and Break have their own undo step names");
            check(WindowQuiet.NodeUndo("straight") == "DeepCarve: Straight" && WindowQuiet.NodeUndo("curved") == "DeepCarve: Curved", "Straight and Curved have their own undo step names");
            check(WindowQuiet.NodeUndo("cusp") == "DeepCarve: Node type" && WindowQuiet.NodeUndo("symmetric") == "DeepCarve: Node type", "node types are \"Node type\"");
            check(WindowQuiet.NodeWord("smooth") == "Smooth" && WindowQuiet.NodeWord("fancy") == null, "node button words; an unknown button is refused");
        }

        private static void Messages(Action<bool, string> check)
        {
            // the start message is built by hand here, because the real one (WindowPanel.Start) reads the granite library
            // and the settings; the live check (WindowLiveTest) checks the real start, views and replies in CorelDRAW
            var samples = new List<JObject>
            {
                new JObject
                {
                    ["type"] = "start", ["units"] = "in",
                    ["lists"] = JObject.FromObject(new { granites = new[] { new { key = "gt/JetBlack", name = "Jet Black", thumb = (string)null, color = "black" } }, fontSets = new[] { "Classic Roman" } }),
                    ["captions"] = JObject.FromObject(new Dictionary<string, string> { ["panels.space-across"] = "Horizontal" }),
                    ["remember"] = JObject.FromObject(new { keep = true, anchor = 7 })
                },
                WindowMessages.Patch(42, WindowKinds.Text, new { check = WindowStatus.Of("Fine") }),
                WindowMessages.Reply("c13", new { changed = "Width" }),
                WindowMessages.Fail("c13", WindowSeq.StaleWords, stale: true),
                WindowMessages.Busy(true, WindowBridge.ClickTwoPointsWords),
                WindowMessages.Fail("c14", WindowBridge.LockedWords, stop: true),
                WindowMessages.Fail("c15", "Sign in", stop: true, locked: true),
            };
            foreach (var kind in WindowKinds.All)
                samples.Add(WindowMessages.View(42, kind, "foot", false, null,
                    new WindowSize { w = 8.2, h = double.NaN, x = 2, y = 0, rot = 0 }, new { count = 1, nothing = (string)null }));
            foreach (var m in samples)
            {
                // the same settings WindowDocker posts with
                var back = JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(m, WindowMessages.Json));
                var missing = WindowMessages.Missing(back);
                check(missing.Count == 0, (string)m["type"] + " message has every key (missing: " + string.Join(", ", missing) + ")");
                check(!WindowMessages.HasBadNumber(back), (string)m["type"] + " message has no NaN or Infinity");
            }
        }

        private static void Status(Action<bool, string> check)
        {
            foreach (var w in WindowStatus.Words) check(new[] { "ok", "warn", "bad", "off" }.Contains(w.Value), w.Key + " has a known class");
            check(WindowStatus.ClassOf("2 open") == "warn" && WindowStatus.ClassOf("3 families") == "warn" && WindowStatus.ClassOf("Over by 7") == "warn", "counted words");
            check(WindowStatus.ClassOf("Too small") == "bad" && WindowStatus.ClassOf("Fits") == "ok" && WindowStatus.ClassOf("Checking…") == "off", "plain words");
            check(WindowStatus.ClassOf("Polished") == null, "a word that is not a status word has no class");
            check(WindowStatus.Smallest(0.5, 0.75).word == "Too small" && WindowStatus.Smallest(1, 0.75).word == "Fits" && WindowStatus.Smallest(null, 0.75) == null, "smallest size word");
            check(WindowStatus.Families(3, 2).word == "3 families" && WindowStatus.Families(2, 3).word == "Fine", "font families word");
            check(WindowStatus.OpenLines(0).word == "Closed" && WindowStatus.OpenLines(2).word == "2 open", "open lines word");
            // the Order tab's status: the order list's words and colors (app.css), never DeepCarve's run-together form
            foreach (var w in WindowStatus.OrderWords) check(new[] { "ok", "warn", "blue", "navy", "teal" }.Contains(w.Value), w.Key + " (order) has a known class");
            var up = WindowStatus.Order("DesignUploaded");
            check(up != null && up.word == "Design uploaded" && up.cls == "blue", "order status Design uploaded is blue");
            check(WindowStatus.Order("READY_TO_SHIP")?.cls == "teal" && WindowStatus.Order("Confirmed")?.cls == "navy"
                  && WindowStatus.Order("revise")?.cls == "warn" && WindowStatus.Order("Delivered")?.cls == "ok", "order status colors");
            check(WindowStatus.Order("Draft")?.cls == "off" && WindowStatus.Order(" ") == null && WindowStatus.Order(null) == null, "order status Draft gray, none when empty");
        }

        private static void Counts(Action<bool, string> check)
        {
            var lines = new[]
            {
                new KeyValuePair<string, int>("family", 6), new KeyValuePair<string, int>("names", 20),
                new KeyValuePair<string, int>("dates", 16), new KeyValuePair<string, int>("epitaph", 30), new KeyValuePair<string, int>(null, 99),
            };
            var none = WindowCounts.Summarize(lines, null);
            check(none.Count == 3 && none[0].letters == 6 && none[1].letters == 36 && none[2].letters == 30, "dates count with names; no role is left out");
            check(none.All(c => c.word == null && c.limit == null), "no limits by default: no word, no color");
            var limited = WindowCounts.Summarize(lines, new Dictionary<string, double> { ["family"] = 12, ["names"] = 30, ["epitaph"] = 0 });
            check(limited[0].word == "Fits" && limited[0].cls == "ok", "within the limit: Fits");
            check(limited[1].word == "Over by 6" && limited[1].cls == "warn", "over the limit: Over by 6, orange-yellow");
            check(limited[2].word == null, "a 0 limit is no limit");
        }

        private static void Contour(Action<bool, string> check)
        {
            check(WindowContour.StartSize(-0.02, 0.015, 0.5) == -0.02, "the last size used comes first");
            check(WindowContour.StartSize(null, 0.015, 0.5) == 0.015 && WindowContour.StartSize(0, 0.015, 0.5) == 0.015 && WindowContour.StartSize(9, 0.015, 0.5) == 0.015, "else the shop's Contour size");
            check(WindowContour.Corner("round") == "Round" && WindowContour.Corner(null) == "Square", "corners");
            check(WindowContour.CheckSize(0, 0.5) != null && WindowContour.CheckSize(0.6, 0.5) != null && WindowContour.CheckSize(-0.015, 0.5) == null, "contour size check");
            // Contour's choices are this PC's own: never copied into a shop setup file
            check(!DeepCarve.Shared.ShopSetupFile.IsSetupKey(WindowContour.KeepKey), "Keep the original (" + WindowContour.KeepKey + ") is not in a shop setup");
        }

        private static void Settings(Action<bool, string> check)
        {
            var defs = WindowSettings.Settings().ToList();
            foreach (var key in new[] { WindowSettings.PresetsKey, WindowCounts.LimitFamily, WindowCounts.LimitNames, WindowCounts.LimitEpitaph })
                check(defs.Any(d => d.Key == key), key + " is a setting");
            check(defs.Where(d => d.Key.StartsWith("lettering.limit-", StringComparison.Ordinal)).All(d => d.Default == 0 && d.Min == 0 && d.Max > 0), "letter limits start empty (0 = no limit)");
            check(defs.Select(d => d.Key).Distinct().Count() == defs.Count, "no setting listed twice");
        }
    }
}
