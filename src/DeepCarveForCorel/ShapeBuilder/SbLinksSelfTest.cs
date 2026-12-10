using System;
using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.Proof3D;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The face page links' pure rules, checked without CorelDRAW (tools\check-build.ps1 runs it: 'FaceLinksSelfTest' is in
    /// its list): which side of a linked face is copied (SbLinks.Decide), when an automatic link runs (SbLinks.LiveReady, SbLinks.WaitCounts),
    /// each page read once in one pass (SbLinks.PageScan), the key of a face view's granite fill (SbLinks.DressKey) and the finish of a part's end view (SbDraw.EndFinishWord).
    /// Since 2026-12-08 also: which face pages a newly drawn stone takes over (SbLinks.Adoptable, SbLinks.LinkFromKey) and the
    /// unfolded box of face views round each part (SbLinks.NetLayout).
    /// Reads no settings and no files.
    /// </summary>
    internal static class FaceLinksSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.Message); } }

            Try("decide", () =>
            {
                const string f0 = "f0", m0 = "m0", f1 = "f1", m1 = "m1";
                Check(SbLinks.Decide(f1, m0, f0, m0, false, false) == SbLinks.Dir.FaceToMain, "only the face page changed: face to stone");
                Check(SbLinks.Decide(f1, m0, f0, m0, true, false) == SbLinks.Dir.FaceToMain, "only the face page changed, on the stone's page: still face to stone");
                Check(SbLinks.Decide(f0, m1, f0, m0, false, false) == SbLinks.Dir.MainToFace, "only the stone changed: stone to face");
                Check(SbLinks.Decide(f1, m1, f0, m0, false, false) == SbLinks.Dir.FaceToMain, "both changed, face page preferred");
                Check(SbLinks.Decide(f1, m1, f0, m0, true, false) == SbLinks.Dir.MainToFace, "both changed, stone's page preferred");
                Check(SbLinks.Decide(f0, m0, f0, m0, true, false) == SbLinks.Dir.None, "nothing changed: nothing copied");
                Check(SbLinks.Decide(f0, m0, f0, m0, false, true) == SbLinks.Dir.FaceToMain, "forced (face page rebuilt): face to stone");
                Check(SbLinks.Decide(f0, m1, f0, m0, true, true) == SbLinks.Dir.FaceToMain, "forced wins over a stone change");
                // no fingerprint kept yet: an empty design on both sides counts as unchanged
                Check(SbLinks.Decide(SbLinks.Empty, SbLinks.Empty, null, null, false, false) == SbLinks.Dir.None, "no mark, both empty: nothing");
                Check(SbLinks.Decide(f1, SbLinks.Empty, null, null, false, false) == SbLinks.Dir.FaceToMain, "no mark, a name typed on the face page: face to stone");
            });

            // owner, 2026-12-09: an empty stone side never wipes the face page while the lettering sits off the face on the stone
            Try("guard empty", () =>
            {
                Check(SbLinks.GuardEmpty(SbLinks.Dir.MainToFace, true, 2) == SbLinks.Dir.None, "stone side empty, its copies outside the face: face page left as is");
                Check(SbLinks.GuardEmpty(SbLinks.Dir.MainToFace, true, 0) == SbLinks.Dir.MainToFace, "stone side empty, no copies anywhere (deleted): copied as before");
                Check(SbLinks.GuardEmpty(SbLinks.Dir.MainToFace, false, 3) == SbLinks.Dir.MainToFace, "stone side not empty: copied as before");
                Check(SbLinks.GuardEmpty(SbLinks.Dir.FaceToMain, true, 3) == SbLinks.Dir.FaceToMain && SbLinks.GuardEmpty(SbLinks.Dir.None, true, 3) == SbLinks.Dir.None,
                      "other steps are kept");
            });

            // owner, 2026-12-09: "it is only linking one at a time" (engraving on several faces)
            Try("several faces", () =>
            {
                // the stone's page: the tablet's front (0..34 x 8..31), its right end view beside it (40..48 x 8..26), the base
                // under the tablet (-7..41 x 0..8): each face's partner box and frame
                SbLinks.Link F(string key, double l, double b, double r, double t)
                    => new SbLinks.Link { Stone = "s1", Key = key, PL = l, PB = b, PR = r, PT = t, MX = l, MY = b, W = r - l, H = t - b };
                var front = F("main.front", 0, 8, 34, 31);
                var right = F("main.right", 40, 8, 48, 26);
                var bas = F("p2.e_front~top", -7, 0, 41, 8);
                var here = new List<SbLinks.Link> { front, right, bas };
                var other = new SbLinks.Link { Stone = "s1", Key = "main.back" };   // linked on another page
                var all = new List<SbLinks.Link>(here) { other };

                // a copy of the Front's lettering
                Check(SbLinks.OwnerOf(5, 15, 25, 20, "s1", "main.front", true, here, all, out _) == front, "a Front copy on the Front: the Front's");
                Check(SbLinks.OwnerOf(33, 15, 36, 20, "s1", "main.front", true, here, all, out _) == front, "a Front copy still touching the Front: the Front's");
                Check(SbLinks.OwnerOf(41, 12, 47, 20, "s1", "main.front", true, here, all, out _) == right, "a Front copy pasted inside the Right End view: the Right End's (was linked to none)");
                Check(SbLinks.OwnerOf(5, 2, 30, 6, "s1", "main.front", true, here, all, out _) == bas, "a Front copy moved onto the Base: the Base's");
                Check(SbLinks.OwnerOf(60, 40, 70, 45, "s1", "main.front", true, here, all, out _) == null, "a Front copy outside every face: unlinked, as before");
                Check(SbLinks.OwnerOf(41, 12, 47, 20, "s1", "main.back", true, here, all, out _) == null, "a copy of a face linked on another page: not this page's");
                Check(SbLinks.OwnerOf(41, 12, 47, 20, "s1", "main.gone", true, here, all, out _) == null, "a copy of a deleted face page of this stone: unlinked");
                Check(SbLinks.OwnerOf(41, 12, 47, 20, null, null, false, here, all, out var acr0) == right && acr0 == null, "a new shape inside the Right End: the Right End's, not across");

                // a shape across two faces
                var g = SbLinks.PickFace(5, 4, 30, 14, here, out var across);
                Check(g == front && across != null && across.Contains(front) && across.Contains(bas) && across.Count == 2,
                      "a panel over the tablet's Front and the Base: the Front (holds its middle), both faces named");
                var g2 = SbLinks.PickFace(5, 1, 30, 10, here, out var across2);
                Check(g2 == bas && across2 != null && across2.Count == 2, "a group mostly on the Base, a little on the Front: the Base");
                Check(SbLinks.PickFace(5, 4, 30, 14, here, out _) != null, "a group spanning faces is never linked to none");
                Check(SbLinks.PickFace(-10, -3, 50, 34, here, out _) == null, "a frame round the stone (covers whole faces): no face");
                Check(SbLinks.PickFace(30, 20, 90, 25, here, out _) == null, "a note mostly beside the stone: no face");
                Check(SbLinks.PickFace(-3, 4, 20, 4, here, out var acr3) == bas && acr3 == null, "a line on the Base: the Base");
                // review, 2026-12-09: only lettering, panels and linked copies are linked across faces
                Check(SbLinks.PickFace(5, 4, 30, 14, here, out var acr4, false) == null && acr4 == null, "a picture across the Front and the Base: no face, as before");
                Check(SbLinks.PickFace(5, 15, 25, 20, here, out _, false) == front, "a picture inside the Front: still the Front's");
                Check(SbLinks.OwnerOf(5, 4, 30, 14, "s1", "main.right", true, here, all, out _, true) == front, "a Right End copy moved across the Front and the Base: the Front's");

                // review, 2026-12-09: a Front copy S (id 7) moved onto the Base on the stone, faces 0 Front, 1 Right, 2 Base
                var moved = new List<(int Id, int Own, int Now)> { (7, 0, 2) };
                // the Base's direction: its stone side changed only because S came onto it
                SbLinks.Dir BaseDir(ISet<int> p) => p.Contains(7) ? SbLinks.Dir.None : SbLinks.Dir.MainToFace;
                // the Front rebuilt (forced, a stone update): S goes back to the Front, the Base no longer copies it
                var back = SbLinks.Settle(3, moved, (i, p) => i == 0 ? SbLinks.Dir.FaceToMain : i == 2 ? BaseDir(p) : SbLinks.Dir.None, out var d1);
                Check(back.Contains(7) && d1[0] == SbLinks.Dir.FaceToMain && d1[2] == SbLinks.Dir.None,
                      "a forced Front and a Front copy on the Base: the copy is the Front's again, no Base step holds it (was deleted, or copied twice)");
                // the Front page edited and preferred: the move is undone, not turned into a copy
                var back2 = SbLinks.Settle(3, moved, (i, p) => i == 0 ? SbLinks.Dir.FaceToMain : i == 2 ? BaseDir(p) : SbLinks.Dir.None, out var d2);
                Check(back2.Count == 1 && d2[2] == SbLinks.Dir.None, "Front page wins: the lettering is not on both faces");
                // the stone preferred (the Front goes stone to face): the move stands, the Base takes S
                var back3 = SbLinks.Settle(3, moved, (i, p) => i == 0 ? SbLinks.Dir.MainToFace : i == 2 ? BaseDir(p) : SbLinks.Dir.None, out var d3);
                Check(back3.Count == 0 && d3[0] == SbLinks.Dir.MainToFace && d3[2] == SbLinks.Dir.MainToFace, "the stone wins: the copy moves to the Base, the Front page loses it");
                // the Base's face page changed too (face to stone): it keeps its direction, S still goes back to the Front
                var back4 = SbLinks.Settle(3, moved, (i, p) => i == 1 ? SbLinks.Dir.None : SbLinks.Dir.FaceToMain, out var d4);
                Check(back4.Contains(7) && d4[0] == SbLinks.Dir.FaceToMain && d4[2] == SbLinks.Dir.FaceToMain, "both faces go to the stone: S back with the Front");
                // a chain: the Base turns face to stone only once S has left it, then its own copy on the Right goes back
                var chain = new List<(int Id, int Own, int Now)> { (7, 0, 2), (8, 2, 1) };
                var back5 = SbLinks.Settle(3, chain, (i, p) => i == 0 ? SbLinks.Dir.FaceToMain : i == 2 ? (p.Contains(7) ? SbLinks.Dir.FaceToMain : SbLinks.Dir.MainToFace) : (p.Contains(8) ? SbLinks.Dir.None : SbLinks.Dir.MainToFace), out var d5);
                Check(back5.SetEquals(new[] { 7, 8 }) && d5[1] == SbLinks.Dir.None, "pulled back in turn: settled in one pass");
                Check(SbLinks.Settle(2, null, (i, p) => SbLinks.Dir.None, out var d6).Count == 0 && d6.Length == 2, "nothing moved: nothing pulled");

                // three faces changed in one pass, each on its own side: every face is copied, and the log names them all
                const string a0 = "a0", a1 = "a1";
                var steps = new List<(string Key, SbLinks.Dir D)>
                {
                    ("main.front", SbLinks.Decide(a1, a0, a0, a0, false, false)),
                    ("main.right", SbLinks.Decide(a0, a1, a0, a0, false, false)),
                    ("p2.e_front~top", SbLinks.Decide(a1, a1, a0, a0, true, false)),
                    ("main.back", SbLinks.Decide(a0, a0, a0, a0, false, false)),
                };
                Check(steps.Count(x => x.D != SbLinks.Dir.None) == 3, "three faces changed: three faces copied in one pass");
                var line = SbLinks.FacesLine(steps);
                Check(line == "main.front to stone, main.right from stone, p2.e_front~top from stone", "the log line lists every face synced, with its direction: " + line);
                Check(SbLinks.FacesLine(null) == "", "no faces: empty");
            });

            Try("assemblies in SbDraw (round 14, owner 2026-12-08)", () =>
            {
                // roles: a sub-base is its own piece type; a base on it stays the first base
                Check(SbDraw.PieceType("sub-base") == "subbase" && SbDraw.PieceType("subbase") == "subbase" && SbDraw.PieceType("base") == "base1"
                      && SbDraw.PieceType("die") == "tablet" && SbDraw.PieceType("nothing") == null && SbDraw.PieceType(null) == null, "roles: sub-base, base, die");
                Check(DeepCarve.Corel.Tools.PieceRoles.Find("subbase") != null, "the sub-base piece type exists in Tools\\Pieces");
                // the old part that a new part replaces: by part id first, the end view apart from its body
                Check(SbDraw.SameRole("p2", false, "Die 2", "tablet", "p2", false, "Die 3"), "same part id, renamed (a die added before it): the same part");
                Check(!SbDraw.SameRole("main", false, "Die", "die", "p2", false, "Die"), "another part id with the same name: not the same part");
                Check(!SbDraw.SameRole("main", true, "Die end view", "end-view", "main", false, "Die") && SbDraw.SameRole("main", true, "Die end view", "end-view", "main", true, "Die end view"),
                      "an end view matches only the end view of its part");
                Check(SbDraw.SameRole(null, false, "Die", "die", "main", false, "Die") && SbDraw.SameRole(null, false, null, "Die", "main", false, "Die")
                      && !SbDraw.SameRole(null, false, "Base", "base", "main", false, "Die"), "a part with no id in its tag (older stones) is matched by name, as before");
                // a piece's main part carries its own finish grid; its wings do not
                Check(SbDraw.IsPieceMain("main", "main") && SbDraw.IsPieceMain("main", null) && SbDraw.IsPieceMain("p2", "p2") && !SbDraw.IsPieceMain("p2-wingL", "p2")
                      && !SbDraw.IsPieceMain("wingL", "main") && !SbDraw.IsPieceMain("wingL", null) && !SbDraw.IsPieceMain(null, "p2"), "each piece's main part");
                // the sizes remembered: the die in the stone's item type (as before), each added piece in its own
                var root = Newtonsoft.Json.Linq.JObject.Parse(@"{ itemType: 'tablet', dims: { length: 24, width: 6, height: 20 },
                    stack: [ { uid: 'p2', role: 'base', piece: { itemType: 'base', dims: { length: 36, width: 14, height: 8 } } },
                             { uid: 'p3', role: 'subbase', piece: { itemType: 'base', dims: { length: 44, width: 18, height: 6 } } } ] }");
                var sizes = SbDraw.PieceSizes(new List<(string, string, string)> { ("main", "main", "tablet"), ("p2", "p2", "shop-base"), ("p3", "p3", null) }, "tablet", root);
                Check(sizes.Count == 3 && sizes[0].Type == "tablet" && (double)sizes[0].Dims["length"] == 24 && sizes[1].Type == "shop-base" && (double)sizes[1].Dims["length"] == 36
                      && sizes[2].Type == "base" && (double)sizes[2].Dims["height"] == 6, "sizes: the die, the base in its part's type, the sub-base in its piece's type");
                var single = SbDraw.PieceSizes(new List<(string, string, string)> { ("main", null, null) }, "tablet", Newtonsoft.Json.Linq.JObject.Parse("{ dims: { length: 24, width: 6, height: 20 } }"));
                Check(single.Count == 1 && single[0].Type == "tablet", "a single stone remembers its sizes as before");
            });

            Try("live", () =>
            {
                Check(SbLinks.LiveReady(false, true, false, false, true) == SbLinks.Live.Go, "a linked drawing, idle: go");
                Check(SbLinks.LiveReady(false, false, false, false, true) == SbLinks.Live.Skip, "not linked: skip");
                Check(SbLinks.LiveReady(true, true, false, false, true) == SbLinks.Live.Wait, "a Shape Builder action at work: wait");
                Check(SbLinks.LiveReady(false, true, true, false, true) == SbLinks.Live.Wait, "mouse button down: wait");
                Check(SbLinks.LiveReady(false, true, false, true, true) == SbLinks.Live.Wait, "text being typed: wait");
                Check(SbLinks.LiveReady(false, true, false, false, false) == SbLinks.Live.Wait, "events off (another tool): wait");
                Check(SbLinks.LiveReady(false, true, false, false, true, true) == SbLinks.Live.Skip, "Undo / Redo by key: skip");
                Check(SbLinks.LiveReady(false, true, false, false, true, false, false) == SbLinks.Live.Wait, "another drawing in front: wait");
                Check(SbLinks.LiveReady(false, false, true, true, false, true, false) == SbLinks.Live.Skip, "not linked wins over every wait");
                // 2026-12-06: between two names the Text tool is still in hand with nothing being edited: wait (a link then
                // disturbed the typing); it never gives up while only typing holds it, other waits still do
                Check(SbLinks.LiveReady(false, true, false, false, true, false, true, true) == SbLinks.Live.Wait, "Text tool in hand, nothing edited: wait");
                Check(SbLinks.LiveReady(false, false, false, false, true, false, true, true) == SbLinks.Live.Skip, "Text tool in hand, not linked: skip");
                // review, owner 2026-12-09: the Shape Builder's face pictures (DrawingWatch.ArtWait)
                Check(DrawingWatch.ArtWait(false, false, false, false) == null, "art: idle: read now");
                Check(DrawingWatch.ArtWait(false, false, true, false) == "tool", "art: Text tool in hand, automatic look: wait (tool)");
                Check(DrawingWatch.ArtWait(false, false, true, true) == null, "art: Text tool in hand, the user's own request: read now");
                Check(DrawingWatch.ArtWait(false, true, true, true) == "typing", "art: text being typed waits even for the user's request");
                Check(DrawingWatch.ArtWait(true, false, false, true) == "mouse", "art: mouse button down waits even for the user's request");
                Check(!SbLinks.WaitCounts(false, false, true, true, true, false), "a wait only for typing is not counted");
                Check(SbLinks.WaitCounts(false, false, true, true, true, true), "the tool could not be read: counted");
                Check(SbLinks.WaitCounts(false, true, true, true, true, false), "typing and mouse down: counted");
                Check(SbLinks.WaitCounts(false, false, false, true, true, false), "typing and another tool at work: counted");
                Check(SbLinks.WaitCounts(false, false, true, false, true, false), "typing and another drawing in front: counted");
                Check(SbLinks.WaitCounts(true, false, true, true, true, false), "typing and a Shape Builder action: counted");
                Check(SbLinks.WaitCounts(false, true, true, true, false, false), "mouse down only: counted");

                // owner, 2026-12-10: the check for changes CorelDRAW raises no event for (a text's font, fill or size)
                const int never = int.MaxValue;
                string PG(bool view = true, bool busy = false, bool events = true, bool front = true, bool linked = true, bool typing = false, bool mouse = false,
                    bool looks = true, int edit = never, int copy = never, int undo = never, bool stuck = false, int look = never, int lookMs = 50)
                    => SbLinks.PollGate(view, busy, events, front, linked, typing, mouse, looks, edit, copy, undo, stuck, look, lookMs);
                Check(PG() == null, "check: looks when the 3D view shows and CorelDRAW is idle");
                Check(PG(view: false) == "view", "check: never when the 3D view does not show");
                Check(PG(busy: true) == "busy" && PG(events: false) == "busy", "check: never while an action, a link or another tool is at work");
                Check(PG(front: false) == "away", "check: never while another program is in front");
                Check(PG(linked: false) == "unlinked", "check: never in a drawing with no linked faces");
                Check(PG(typing: true) == "typing" && PG(mouse: true) == "mouse" && PG(looks: false) == "tool", "check: never while text is typed, a mouse button is down or a drawing tool is in hand");
                Check(PG(edit: Proof3DSteps.QuietMs - 1) == "edit" && PG(edit: Proof3DSteps.QuietMs) == null, "check: an edit just heard is left to the events' own link");
                Check(PG(copy: Proof3DSteps.LinkQuietMs - 1) == "link" && PG(copy: Proof3DSteps.LinkQuietMs) == null, "check: the 1 s wait after a link copy is kept");
                Check(PG(undo: SbLinks.PollUndoHoldMs - 1) == "undo" && PG(undo: SbLinks.PollUndoHoldMs) == null, "check: held off after Undo / Redo keys (a link would lose Redo)");
                Check(PG(stuck: true) == "stuck", "check: stops when its links leave something to link");
                Check(PG(look: SbLinks.PollMs - 1) == "pace" && PG(look: SbLinks.PollMs) == null, "check: at most every " + SbLinks.PollMs + " ms");
                Check(PG(look: 1500, lookMs: 200) == "pace" && PG(look: 1600, lookMs: 200) == null, "check: a slow look is spaced out (an eighth of CorelDRAW's time at most)");
                Check(SbLinks.PollMs >= 500 && SbLinks.PollMs <= 800, "check: about every 0.7 s");
                Check(SbLinks.PollSpacing(0) == SbLinks.PollMs && SbLinks.PollSpacing(50) == SbLinks.PollMs && SbLinks.PollSpacing(200) == 1600 && SbLinks.PollSpacing(99999) == 10000 && SbLinks.PollSpacing(-5) == SbLinks.PollMs,
                    "check: the spacing follows the look's own time, between 0.7 s and 10 s");
                Check(!SbLinks.PollGivesUp(0) && !SbLinks.PollGivesUp(1) && SbLinks.PollGivesUp(2), "check: gives up after two links in a row that left something to link");
                // review 2026-12-10: fonts tried one after another (each link leaves nothing) never stop the check
                Check(SbLinks.PollStreakAfter(0, false) == 0 && SbLinks.PollStreakAfter(1, false) == 0 && SbLinks.PollStreakAfter(0, true) == 1 && SbLinks.PollStreakAfter(1, true) == 2
                    && !SbLinks.PollGivesUp(SbLinks.PollStreakAfter(SbLinks.PollStreakAfter(0, false), false)) && SbLinks.PollGivesUp(SbLinks.PollStreakAfter(SbLinks.PollStreakAfter(0, true), true)),
                    "check: only a link that left something to link counts toward giving up");
                Check(SbLinks.PollHostIdle(true, false, 0) && !SbLinks.PollHostIdle(false, false, 0) && !SbLinks.PollHostIdle(true, true, 0)
                    && !SbLinks.PollHostIdle(true, false, 0x4) && !SbLinks.PollHostIdle(true, false, 0x10) && !SbLinks.PollHostIdle(true, false, 0x2) && SbLinks.PollHostIdle(true, false, 0x1),
                    "check: never while a CorelDRAW dialog, a menu or a drop-down list is open");
                // the worst wait from a change to the 3D view asking for the designs: one check interval, then the wait after the copy
                Check(SbLinks.PollMs + Proof3DSteps.LinkQuietMs <= 1800, "check: found and linked, the designs are asked for within 1.8 s");
            });

            Try("page scan", () =>
            {
                // 2026-12-07: in one Links pass each page's stone parts are read once, however many stones look for theirs
                var pages = new List<string> { "notes", "A,B", "C", "bad", "A" };
                var asked = new List<string>();
                var scan = new SbLinks.PageScan<string, string>(pages, p =>
                {
                    asked.Add(p);
                    if (p == "bad") throw new InvalidOperationException("unreadable page");
                    return p == "notes" ? null : new List<string>(p.Split(','));
                }, x => x);
                Check(scan.MainIndex("B") == 1, "stone B: its page is the second");
                Check(scan.MainIndex("A") == 1, "stone A: the first page holding it, not the later one");
                Check(scan.MainIndex("C") == 2, "stone C: the third page");
                Check(scan.On(1).Count == 2, "the parts of a page that was looked through");
                Check(scan.Reads == 3 && asked.Count == 3, "three stones, three pages read once each");
                Check(scan.MainIndex("D") == -1, "a stone on no page: none");
                Check(scan.Reads == 5 && asked.Count == 5, "every page read once in all");
                Check(scan.On(3).Count == 0 && scan.On(0).Count == 0, "a page that cannot be read, or reads nothing, holds nothing");
                Check(scan.MainIndex("") == -1 && scan.MainIndex(null) == -1, "no stone: none");
                Check(scan.Reads == 5, "nothing read again");
            });

            Try("dress key", () =>
            {
                var a = SbLinks.DressKey("{\"Key\":\"jet-black\",\"Finish\":\"Polish\"}#1", "jet-black", "polished", null);
                var b = SbLinks.DressKey("{\"Key\":\"jet-black\",\"Finish\":\"Polish\"}#1", "jet-black", "polished", null);
                var c = SbLinks.DressKey("{\"Key\":\"jet-black\",\"Finish\":\"Pitched\"}#1", "jet-black", "rock", null);
                Check(a == b, "same fill: same key");
                Check(a != c, "another finish: another key");
                Check(!string.IsNullOrEmpty(a) && a.Length == 16, "a short key (16 hex digits)");
                var m1 = SbLinks.DressKey(null, "jet-black", "polished", null);
                var m2 = SbLinks.DressKey("", "jet-black", "steeled", null);
                var m3 = SbLinks.DressKey(null, "jet-black", "polished", "polished");
                Check(m1 != m2, "no outline tag: the mark's finish counts");
                Check(m1 != m3, "no outline tag: the mark's Looks Like counts");
                Check(m1 == SbLinks.DressKey("  ", " jet-black ", "polished ", null), "blank tag and spaces: same key");
            });

            Try("end finish", () =>
            {
                Check(SbDraw.EndFinishWord(null) == null, "no faces: no finish");
                Check(SbDraw.EndFinishWord(new JObject()) == null, "empty faces: no finish");
                Check(SbDraw.EndFinishWord(JObject.Parse("{\"front\":\"polished\",\"right\":\"rock\",\"left\":\"steeled\"}")) == "rock", "the right end wins");
                Check(SbDraw.EndFinishWord(JObject.Parse("{\"front\":\"polished\",\"left\":\"steeled\"}")) == "steeled", "then the left end");
                Check(SbDraw.EndFinishWord(JObject.Parse("{\"front\":\"polished\",\"end\":\"sawn\"}")) == "sawn", "then an end face");
                Check(SbDraw.EndFinishWord(JObject.Parse("{\"front\":\"polished\",\"top\":\"rock\"}")) == "polished", "else the front's");
                Check(SbDraw.EndFinishWord(JObject.Parse("{\"right\":{\"finish\":\" rock \"}}")) == "rock", "an object with a finish, trimmed");
                Check(SbDraw.EndFinishWord(JObject.Parse("{\"right\":\"\",\"left\":\"sawn\"}")) == "sawn", "a blank right end is skipped");
                Check(SbDraw.MapFinish("rock") == GraniteFinish.Pitched, "rock maps to Pitched");
                Check(SbDraw.MapFinish(SbDraw.EndFinishWord(JObject.Parse("{\"right\":\"steeled\"}"))) == GraniteFinish.Frost, "a steeled end maps to Frost");
                // dusted is its own finish since 2026-12-06 (it drew as Steeled before); frost and frosted stay Steeled
                Check(SbDraw.MapFinish("dusted") == GraniteFinish.Dusted && SbDraw.MapFinish(" Dusted ") == GraniteFinish.Dusted, "dusted maps to Dusted");
                Check(SbDraw.MapFinish("frosted") == GraniteFinish.Frost && SbDraw.MapFinish("frost") == GraniteFinish.Frost, "frost and frosted stay Steeled");
                Check(SbDraw.MapFinish("my-dusted", "steeled") == GraniteFinish.Frost, "a shop finish that looks steeled is Steeled");
            });

            // owner, 2026-12-08: the front view's margins and chamfers as the builder sends them (front.bands)
            Try("front bands", () =>
            {
                Check(SbDraw.ReadBands(null, "Base").Count == 0 && SbDraw.ReadBands(new JObject(), "Base").Count == 0, "no bands: none (an older page)");
                // a base 36 wide, 8 high: its polished 2" top margin (outer run along the top, inner line 2" down)
                var bands = SbDraw.ReadBands(JArray.Parse(@"[
                    { ""kind"": ""band"", ""key"": ""p2.e_front~top"", ""name"": ""Top edge"", ""finish"": ""polished"", ""look"": ""polished"", ""w"": 2,
                      ""points"": [[0,8],[36,8],[34,6],[2,6]], ""inner"": [[2,6],[34,6]] },
                    { ""kind"": ""band"", ""points"": [[1,1]] },
                    ""not a band"",
                    { ""kind"": ""wing"", ""key"": ""wingL"", ""finish"": ""rock"", ""points"": [[0,0],[4,0],[4,10],[0,10]] }
                ]"), "Base");
                Check(bands.Count == 2, "a band with too few points or no object is left out, never a stop: " + bands.Count);
                var m = bands[0];
                Check(m.Kind == "band" && m.Key == "p2.e_front~top" && m.Finish == "polished" && Math.Abs(m.W - 2) < 1e-9, "the margin's key, finish and width");
                Check(Math.Abs(m.Path.Left) < 1e-9 && Math.Abs(m.Path.Right - 36) < 1e-9 && Math.Abs(m.Path.Bottom - 6) < 1e-9 && Math.Abs(m.Path.Top - 8) < 1e-9,
                      "the margin is drawn where the builder paints it (0..36 across, 6..8 up), part-local");
                Check(m.Inner.Count == 2 && Math.Abs(m.Inner[1].X - 34) < 1e-9 && Math.Abs(m.Inner[1].Y - 6) < 1e-9, "the inner line is read");
                Check(bands[1].Kind == "wing" && bands[1].Finish == "rock" && bands[1].Inner.Count == 0, "an own-finish wing comes in as an area");
                Check(SbDraw.BandLineK("polished") > 50 && SbDraw.BandLineK("rock") < 50 && SbDraw.BandLineK(null) < 50, "a polished band's line is dark, any other light");
            });

            Try("adopt", () =>
            {
                // owner, 2026-12-08: faces imported before the stone is drawn link once it is
                Func<string, bool> mains = id => id == "other";
                Check(SbLinks.Adoptable(null, null, "new", mains), "a page with no stone: taken over");
                Check(SbLinks.Adoptable("", "old", "new", mains), "a page with a blank stone: taken over");
                Check(SbLinks.Adoptable("old", "old", "new", mains), "a page of the edited stone that is on no page any more: taken over");
                Check(!SbLinks.Adoptable("other", "other", "new", mains), "a page of the edited stone that is still on a page: left");
                Check(!SbLinks.Adoptable("third", "old", "new", mains), "a page of another stone: left");
                Check(!SbLinks.Adoptable("third", null, "new", mains), "a page of another stone, nothing edited: left");
                Check(!SbLinks.Adoptable("new", "new", "new", mains), "a page already of the new stone: left");
                Check(!SbLinks.Adoptable(null, null, "", mains), "no new stone: nothing");
                Check(!SbLinks.Adoptable("old", "old", "new", null), "no way to look: left");
                var f = SbLinks.LinkFromKey("main.front");
                Check((string)f["view"] == "front" && (string)f["part"] == "main", "front: the part's front view");
                Check((string)SbLinks.LinkFromKey("main.wingL")["view"] == "front", "a wing: the front view");
                Check((string)SbLinks.LinkFromKey("die.right")["view"] == "end" && (string)SbLinks.LinkFromKey("die.right")["part"] == "die", "right end: the end view");
                Check((string)SbLinks.LinkFromKey("main.top")["view"] == null, "top: a face view");
                Check((string)SbLinks.LinkFromKey("main.e_front~top")["view"] == null, "an edge: a face view");
                Check((string)SbLinks.LinkFromKey("front")["view"] == null && (string)SbLinks.LinkFromKey("front")["part"] == "", "no part: a face view");
                Check(SbLinks.FaceIdOf("main.e_front~top") == "e_front~top" && SbLinks.FaceIdOf("top") == "top" && SbLinks.FaceIdOf(null) == "", "face ids");
            });

            Try("unfolded box", () =>
            {
                // owner, 2026-12-08: the front in the middle, top above, bottom below, left end left, right end right, back
                // right of the right end; edge strips between their faces; anything else in a row below
                const double g = 6, lr = 0.6;
                var F = new SbLinks.NetBox(0, 0, 36, 24);
                SbLinks.NetFace N(string face, double w, double h) => new SbLinks.NetFace { Key = "main." + face, Face = face, W = w, H = h, LabelW = 1 };
                var faces = new List<SbLinks.NetFace>
                {
                    N("top", 36, 8), N("back", 36, 24), N("left", 8, 24), N("right", 8, 24), N("bottom", 36, 8),
                    N("e_front~top", 36, 1), N("e_left~front", 1, 24), N("c_tl", 2, 2), N("zz", 3, 3), N("e_top~back", 36, 1)
                };
                var taken = new List<SbLinks.NetBox> { F };
                var at = SbLinks.NetLayout(F, null, faces, g, lr, taken);
                Check(at.Count == faces.Count, "every face placed");
                SbLinks.NetBox Occ(SbLinks.NetFace f) { var p = at[f.Key]; return new SbLinks.NetBox(p.X, p.Y, p.X + Math.Max(f.W, f.LabelW), p.Y + f.H + lr); }
                var by = new Dictionary<string, SbLinks.NetBox>();
                foreach (var f in faces) by[f.Face] = Occ(f);
                const double e = 1e-6;
                Check(Math.Abs(by["top"].L - 0) < e && by["top"].B >= F.T + g - e, "top centered above the front");
                Check(by["e_front~top"].B >= F.T + g - e && by["top"].B >= by["e_front~top"].T + g - e, "front/top edge between the front and the top");
                Check(Math.Abs(by["bottom"].L - 0) < e && by["bottom"].T <= F.B - g + e, "bottom centered below the front");
                Check(by["left"].R <= F.L - g + e && Math.Abs(by["left"].B - F.B) < e, "left end left of the front, bottoms level");
                Check(by["e_left~front"].R <= F.L - g + e && by["left"].R <= by["e_left~front"].L - g + e, "left/front edge between the left end and the front");
                Check(by["right"].L >= F.R + g - e && Math.Abs(by["right"].B - F.B) < e, "right end right of the front, bottoms level");
                Check(by["back"].L >= by["right"].R + g - e && Math.Abs(by["back"].B - F.B) < e, "back right of the right end");
                double netLow = Math.Min(F.B, new[] { "top", "back", "left", "right", "bottom", "e_front~top", "e_left~front" }.Min(k => by[k].B));
                var row = new[] { "c_tl", "zz", "e_top~back" };
                Check(row.All(k => by[k].T <= netLow - g + e), "corners, unknown faces and other edges in a row below everything");
                Check(row.Select(k => by[k].T).Distinct().Count() == 1 && by["c_tl"].L < by["zz"].L && by["zz"].L < by["e_top~back"].L, "the row: one line, in order");
                Check(NoOverlap(faces.Select(Occ).Concat(new[] { F }).ToList()), "nothing overlaps");

                // the end view is the right end's own view: the back goes right of it
                var E = new SbLinks.NetBox(42, 0, 50, 24);
                var two = new List<SbLinks.NetFace> { N("back", 36, 24), N("top", 36, 8) };
                var at2 = SbLinks.NetLayout(F, E, two, g, lr, new List<SbLinks.NetBox> { F, E });
                Check(at2["main.back"].X >= E.R + g - e && Math.Abs(at2["main.back"].Y - F.B) < e, "back right of the end view");

                // no front view: all in one row under what is there
                var at3 = SbLinks.NetLayout(null, null, new List<SbLinks.NetFace> { N("top", 10, 2), N("left", 3, 5) }, g, lr, new List<SbLinks.NetBox> { F }, 0);
                Check(Math.Abs(at3["main.top"].X) < e && at3["main.left"].X >= 10 + g - e, "no front: a row from the left");
                Check(at3["main.top"].Y + 2 + lr <= F.B - g + e && Math.Abs(at3["main.top"].Y + 2 - (at3["main.left"].Y + 5)) < e, "no front: the row under the stone, tops level");

                // a slant: its slant face takes the top's place
                var at4 = SbLinks.NetLayout(F, null, new List<SbLinks.NetFace> { N("face", 36, 20), N("frontNosing", 36, 2) }, g, lr, new List<SbLinks.NetBox> { F });
                Check(at4["main.face"].Y >= F.T + g - e, "slant face above the front");
                Check(at4["main.frontNosing"].Y + 2 + lr <= F.B - g + e, "a profile strip with no place: in the row");

                // two parts, a die on a base: the nets keep clear of each other and of both parts
                var die = new SbLinks.NetBox(6, 8, 30, 32);
                var bas = new SbLinks.NetBox(0, 0, 36, 8);
                var shared = new List<SbLinks.NetBox> { die, bas };
                SbLinks.NetFace P(string part, string face, double w, double h) => new SbLinks.NetFace { Key = part + "." + face, Face = face, W = w, H = h, LabelW = 2 };
                var dieF = new List<SbLinks.NetFace> { P("die", "top", 24, 6), P("die", "bottom", 24, 6), P("die", "left", 6, 24), P("die", "right", 6, 24), P("die", "back", 24, 24) };
                var baseF = new List<SbLinks.NetFace> { P("base", "top", 36, 14), P("base", "bottom", 36, 14), P("base", "left", 14, 8), P("base", "right", 14, 8), P("base", "back", 36, 8) };
                var a1 = SbLinks.NetLayout(die, null, dieF, g, lr, shared, null, new List<SbLinks.NetBox> { bas });
                var a2 = SbLinks.NetLayout(bas, null, baseF, g, lr, shared, null, new List<SbLinks.NetBox> { die });
                var all = new List<SbLinks.NetBox> { die, bas };
                foreach (var f in dieF) { var p = a1[f.Key]; all.Add(new SbLinks.NetBox(p.X, p.Y, p.X + Math.Max(f.W, f.LabelW), p.Y + f.H + lr)); }
                foreach (var f in baseF) { var p = a2[f.Key]; all.Add(new SbLinks.NetBox(p.X, p.Y, p.X + Math.Max(f.W, f.LabelW), p.Y + f.H + lr)); }
                Check(NoOverlap(all), "two parts: nothing overlaps");
                Check(a1["die.back"].X >= a1["die.right"].X + 6 + g - e, "two parts: the die's back right of its right end");
                // each top above its own part or in the row, never stacked above the other part's net (2026-12-08)
                Check(Math.Abs(a1["die.top"].X - 6) < e && Math.Abs(a1["die.top"].Y - (die.T + g)) < e, "two parts: the die's top right above the die");
                Check(a2["base.top"].Y + 14 + lr <= bas.B - g + e, "two parts: the base's top (on the die's place) in the row below");
                Check(a1["die.bottom"].Y + 6 + lr <= bas.B - g + e, "two parts: the die's bottom (on the base's place) in the row below");
                Check(Math.Abs(a2["base.bottom"].X - 0) < e && a2["base.bottom"].Y + 14 + lr <= bas.B - g + e, "two parts: the base's bottom centered below the base");
                // the other order gives the same tops
                var shared2 = new List<SbLinks.NetBox> { die, bas };
                var b2 = SbLinks.NetLayout(bas, null, baseF, g, lr, shared2, null, new List<SbLinks.NetBox> { die });
                var b1 = SbLinks.NetLayout(die, null, dieF, g, lr, shared2, null, new List<SbLinks.NetBox> { bas });
                Check(Math.Abs(b1["die.top"].Y - a1["die.top"].Y) < e && b2["base.top"].Y + 14 + lr <= bas.B - g + e, "two parts: the tops do not depend on the order");

                // every part's net first, the rows after (NetLayoutAll): the die's row (its bottom on the base's place, a
                // corner) does not push the base's bottom away from the base
                var dieN = new SbLinks.NetPart
                {
                    Front = die, Others = new List<SbLinks.NetBox> { bas },
                    Faces = new List<SbLinks.NetFace> { P("die", "top", 24, 6), P("die", "bottom", 24, 6), P("die", "c_tl", 2, 2) }
                };
                var baseN = new SbLinks.NetPart { Front = bas, Others = new List<SbLinks.NetBox> { die }, Faces = new List<SbLinks.NetFace> { P("base", "bottom", 36, 14) } };
                var c = SbLinks.NetLayoutAll(new List<SbLinks.NetPart> { dieN, baseN }, g, lr, new List<SbLinks.NetBox> { die, bas });
                Check(c.Count == 4, "rows after the nets: every face placed");
                Check(Math.Abs(c["base.bottom"].X - 0) < e && Math.Abs(c["base.bottom"].Y - (bas.B - g - (14 + lr))) < e, "rows after the nets: the base's bottom right below the base");
                Check(c["die.bottom"].Y + 6 + lr <= c["base.bottom"].Y - g + e && c["die.c_tl"].Y + 2 + lr <= c["base.bottom"].Y - g + e, "rows after the nets: the die's row below the base's bottom");
                var allC = new List<SbLinks.NetBox> { die, bas };
                foreach (var f in dieN.Faces.Concat(baseN.Faces)) { var p = c[f.Key]; allC.Add(new SbLinks.NetBox(p.X, p.Y, p.X + Math.Max(f.W, f.LabelW), p.Y + f.H + lr)); }
                Check(NoOverlap(allC), "rows after the nets: nothing overlaps");

                // owner, 2026-12-09: an assembly keeps its stacked front view whole and its other faces go beside it, a row
                // per piece, the first row's top level with the stone's top
                var stoneBox = new SbLinks.NetBox(Math.Min(die.L, bas.L), bas.B, Math.Max(die.R, bas.R), die.T);
                var note = new SbLinks.NetBox(stoneBox.R + 7, die.T - 3, stoneBox.R + 9, die.T);   // something already on the page
                var takenB = new List<SbLinks.NetBox> { die, bas, note };
                var rowDie = new List<SbLinks.NetFace> { P("die", "top", 24, 6), P("die", "back", 24, 24) };
                var rowBase = new List<SbLinks.NetFace> { P("base", "top", 36, 14) };
                var bsd = SbLinks.BesideLayout(stoneBox, new List<IList<SbLinks.NetFace>> { rowDie, rowBase }, g, lr, takenB);
                Check(bsd.Count == 3, "beside the assembly: every face placed");
                Check(bsd.Values.All(p => p.X >= stoneBox.R + g - e), "beside the assembly: every view right of the stone (its front view stays whole)");
                Check(Math.Abs(bsd["die.top"].Y + 6 + lr - stoneBox.T) < e && Math.Abs(bsd["die.back"].Y + 24 + lr - stoneBox.T) < e, "beside the assembly: the first row's tops level with the stone's top");
                Check(bsd["die.top"].X >= note.R + g - e, "beside the assembly: a view moves right past what is on the page");
                Check(bsd["base.top"].Y + 14 + lr <= Math.Min(bsd["die.top"].Y, bsd["die.back"].Y) - g + e, "beside the assembly: the next piece's row below the first");
                var allB = new List<SbLinks.NetBox> { die, bas, note };
                foreach (var f in rowDie.Concat(rowBase)) { var p = bsd[f.Key]; allB.Add(new SbLinks.NetBox(p.X, p.Y, p.X + Math.Max(f.W, f.LabelW), p.Y + f.H + lr)); }
                Check(NoOverlap(allB), "beside the assembly: nothing overlaps");
            });

            // round 17 (owner, 2026-12-08): the Engravable switch on each face and the note for pages imported piece by piece
            Try("round 17 faces", () => fails.AddRange(SbFaces.SelfTest17()));

            return fails;
        }

        // true when no two boxes overlap (touching is allowed)
        private static bool NoOverlap(List<SbLinks.NetBox> boxes)
        {
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    var a = boxes[i]; var b = boxes[j];
                    if (a.L < b.R - 1e-6 && a.R > b.L + 1e-6 && a.B < b.T - 1e-6 && a.T > b.B + 1e-6) return false;
                }
            return true;
        }
    }
}
