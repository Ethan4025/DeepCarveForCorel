using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The CorelDRAW checks of the DeepCarve window (build plan 7.3), code only: a NEW scratch drawing, sample shapes,
    /// PASS/FAIL lines with timings in the DeepCarve log, then the drawing is closed without saving. No order writes, no
    /// uploads, nothing sent anywhere. Run from Settings > Shop > CorelDRAW > DeepCarve window checks (shown only while the
    /// Shape Builder admin switch is on; WindowLiveTest.Run directly, so the stale and locked-layer refusals are checked
    /// too). The hidden tool dev.window-tests is on no menu, so nothing starts it from outside the add-on.
    /// </summary>
    internal static class WindowLiveTest
    {
        public static void Run()
        {
            var app = ToolKit.App ?? throw new ToolStop("CorelDRAW is not ready.");
            int pass = 0, fail = 0;
            void Line(bool ok, string what) { if (ok) pass++; else fail++; Log.Write("window test " + (ok ? "PASS" : "FAIL") + ": " + what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { Line(false, what + ": " + ex.GetType().Name + " " + ex.Message); } }

            Document doc = null;
            try
            {
                doc = app.CreateDocument();
                doc.Unit = cdrUnit.cdrInch;
                var layer = doc.ActiveLayer;

                // sample shapes: a piece, artistic text, a P-shaped curve
                var piece = layer.CreateRectangle2(1, 1, 8, 4);
                ToolKit.SetTag(piece, Pieces.PieceTag, "1");
                var text = layer.CreateArtisticText(2, 6, "HARRIS", Font: "Arial", Size: 72);
                var curve = layer.CreateEllipse2(10, 3, 1, 1.5).Also(s => s.ConvertToCurves());

                string KindOf(params Shape[] shapes)
                {
                    var r = app.CreateShapeRange();
                    foreach (var s in shapes) r.Add(s);
                    r.CreateSelection();
                    return WindowRead.Read().Kind;
                }

                // C16: what each selection shows
                Try("kinds", () =>
                {
                    doc.ClearSelection();
                    Line(WindowRead.Read().Kind == WindowKinds.None, "nothing selected -> none");
                    Line(KindOf(piece) == WindowKinds.Piece, "a tagged rectangle -> piece");
                    Line(KindOf(text) == WindowKinds.Text, "artistic text -> text");
                    Line(KindOf(curve) == WindowKinds.Lines, "a curve -> lines");
                    Line(KindOf(piece, text) == WindowKinds.Mixed, "piece + text -> mixed");
                });

                // C13: one shape is read and its view built in 30 ms or less
                Try("speed", () =>
                {
                    KindOf(text);
                    var sw = Stopwatch.StartNew();
                    var sel = WindowRead.Read();
                    var view = WindowRead.View(sel, 1);
                    sw.Stop();
                    Line(sw.ElapsedMilliseconds <= 30, "1-shape view in " + sw.ElapsedMilliseconds + " ms");
                    int size = view.ToString(Newtonsoft.Json.Formatting.None).Length;
                    Line(size < 20000 && !WindowMessages.HasBadNumber(view), "view is " + size + " characters, no NaN");
                });

                // C14: a size change is one undo step
                Try("one undo per change", () =>
                {
                    KindOf(curve);
                    double before = curve.SizeWidth;
                    new PageCalls().Set("size.w", "2", false);
                    double after = curve.SizeWidth;
                    Line(Math.Abs(after - 2) < 0.001, "width set to 2 in (" + after.ToString("0.###") + ")");
                    doc.Undo(1);
                    Line(Math.Abs(curve.SizeWidth - before) < 0.001, "one Undo puts the width back");
                });

                // C8: width % keeps text as text
                Try("text width", () =>
                {
                    KindOf(text);
                    new PageCalls().Set("text.widthPct", "80", false);
                    Line(text.Type == cdrShapeType.cdrTextShape, "80 % width: still text");
                    text.GetMatrix(out double d11, out double d12, out double d21, out double d22, out _, out _);
                    var ws = WindowUnits.WidthAndSlant(d11, d12, d21, d22);
                    Line(Math.Abs(ws.WidthPct - 80) < 1, "reads back as " + ws.WidthPct.ToString("0.#") + " %");
                });

                // text alignment (Spacing tab): every choice on artistic and paragraph text together, one Undo step each,
                // the view shows the current one and none when the texts differ, an unknown value is refused
                Try("text alignment", () =>
                {
                    var para = layer.CreateParagraphText(2, 12, 7, 10, "IN LOVING MEMORY OF OUR PARENTS", Font: "Arial", Size: 24);
                    try
                    {
                        string ViewAlign() => (string)WindowRead.View(WindowRead.Read(), 1)["data"]?["align"];
                        Line(KindOf(text, para) == WindowKinds.Text, "artistic + paragraph text -> text");
                        var choices = new[]
                        {
                            ("left", cdrAlignment.cdrLeftAlignment), ("center", cdrAlignment.cdrCenterAlignment),
                            ("right", cdrAlignment.cdrRightAlignment), ("full", cdrAlignment.cdrFullJustifyAlignment),
                            ("force", cdrAlignment.cdrForceJustifyAlignment),
                        };
                        foreach (var (word, want) in choices)
                        {
                            new PageCalls().Set("text.align", word, false);
                            Line(text.Text.Story.Alignment == want && para.Text.Story.Alignment == want, word + ": artistic and paragraph text both set");
                            Line(ViewAlign() == word, word + ": the view shows it as current");
                        }
                        doc.Undo(1);
                        Line(text.Text.Story.Alignment == cdrAlignment.cdrFullJustifyAlignment && para.Text.Story.Alignment == cdrAlignment.cdrFullJustifyAlignment,
                            "one Undo puts Force justify back to Full justify on both");
                        KindOf(text);
                        new PageCalls().Set("text.align", "left", false);
                        KindOf(text, para);
                        Line(ViewAlign() == null, "texts with different alignments: none shown as current");
                        bool refused = false;
                        try { new PageCalls().Set("text.align", "middle", false); } catch (ToolStop) { refused = true; }
                        Line(refused && text.Text.Story.Alignment == cdrAlignment.cdrLeftAlignment, "an unknown alignment is refused, nothing changed");
                    }
                    finally { try { para.Delete(); } catch { } }
                });

                // a stale edit is refused when the selection moved
                Try("stale guard", () =>
                {
                    var book = new WindowSeqBook();
                    KindOf(curve);
                    var k1 = WindowRead.SelectionKey(WindowRead.Read(), doc);
                    KindOf(text);
                    var k2 = WindowRead.SelectionKey(WindowRead.Read(), doc);
                    book.Add(1, k1); book.Add(2, k2);
                    Line(book.Stale(1), "an edit typed for the curve never lands on the text");
                });

                // the real messages: the start message and the view (and slow checks) of each kind have every key, no NaN
                Try("real messages", () =>
                {
                    var start = WindowPanel.Start();
                    Line(WindowMessages.Missing(start).Count == 0 && !WindowMessages.HasBadNumber(start), "the start message has every key, no NaN");
                    foreach (var shapes in new[] { new Shape[0], new[] { piece }, new[] { text }, new[] { curve }, new[] { piece, text } })
                    {
                        if (shapes.Length == 0) doc.ClearSelection(); else KindOf(shapes);
                        var sel = WindowRead.Read();
                        var view = WindowRead.View(sel, 1);
                        Line(WindowMessages.Missing(view).Count == 0 && !WindowMessages.HasBadNumber(view), sel.Kind + " view has every key, no NaN");
                        var patch = WindowRead.Patch(sel, null, 1);
                        if (patch != null) Line(WindowMessages.Missing(patch).Count == 0 && !WindowMessages.HasBadNumber(patch), sel.Kind + " slow checks have every key, no NaN");
                    }
                });

                // real "call" messages through WindowBridge: a closed subscription, a stale view and a locked layer are refused
                Try("bridge refusals", () => Bridge(app, doc, curve, text, Line));

                // more than 200 shapes: the "many" view, read and built in 50 ms or less (C13)
                Try("many", () =>
                {
                    var r = app.CreateShapeRange();
                    for (int i = 0; i < 201; i++) r.Add(layer.CreateRectangle2(12 + (i % 20) * 0.1, 5 + (i / 20) * 0.1, 0.05, 0.05));
                    r.CreateSelection();
                    var sw = Stopwatch.StartNew();
                    var sel = WindowRead.Read();
                    WindowRead.View(sel, 1);
                    sw.Stop();
                    Line(sel.Kind == WindowKinds.Many, "201 shapes -> many");
                    Line(sw.ElapsedMilliseconds <= 50, "the many view in " + sw.ElapsedMilliseconds + " ms (50 ms or less)");
                });
            }
            catch (Exception ex) { Line(false, "set-up: " + ex.Message); }
            finally
            {
                try { if (doc != null) { doc.Dirty = false; ((IVGDocument)doc).Close(); } } catch (Exception ex) { Log.Write("window test: scratch drawing not closed: " + ex.Message); }
            }
            Log.Write("window tests: " + pass + " passed, " + fail + " failed");
            ToolDialogs.Info("DeepCarve window checks", pass + " passed, " + fail + " failed. The lines are in " + Log.FilePath + ".");
        }

        /// <summary>
        /// Sends "call" messages the way the page does, through WindowBridge.Handle, to a window that is never shown (its
        /// messages go to a list): each refusal must come back as the page would get it, and nothing may change.
        /// </summary>
        private static void Bridge(Application app, Document doc, Shape curve, Shape text, Action<bool, string> line)
        {
            var w = new WindowDocker(app);
            var posted = new List<JObject>();
            w.Spy = json => { try { posted.Add(JObject.Parse(json)); } catch { } };
            JObject Ask(string id, JObject args)
            {
                posted.Clear();
                var msg = new JObject { ["type"] = "call", ["id"] = id, ["panel"] = "win", ["action"] = "set", ["args"] = args };
                WindowBridge.Handle(w, msg.ToString(Newtonsoft.Json.Formatting.None));
                return posted.LastOrDefault(m => (string)m["type"] == "reply" && (string)m["id"] == id);
            }
            bool Refused(JObject r) => r != null && (bool?)r["ok"] == false;

            var r1 = app.CreateShapeRange(); r1.Add(curve); r1.CreateSelection();
            double before = curve.SizeWidth;

            // a closed subscription: "Locked"
            JObject reply;
            SubscriptionLock.TestClosed = true;
            try { reply = Ask("t1", new JObject { ["field"] = "size.w", ["value"] = "3" }); }
            finally { SubscriptionLock.TestClosed = false; }
            line(Refused(reply) && (bool?)reply["locked"] == true, "subscription closed: the change is refused as Locked");
            line(Math.Abs(curve.SizeWidth - before) < 0.001, "subscription closed: nothing changed");

            // the same for text alignment
            var rt = app.CreateShapeRange(); rt.Add(text); rt.CreateSelection();
            var alignBefore = text.Text.Story.Alignment;
            SubscriptionLock.TestClosed = true;
            try { reply = Ask("t1a", new JObject { ["field"] = "text.align", ["value"] = "force" }); }
            finally { SubscriptionLock.TestClosed = false; }
            line(Refused(reply) && (bool?)reply["locked"] == true && text.Text.Story.Alignment == alignBefore, "subscription closed: Force justify is refused as Locked, nothing changed");
            r1.CreateSelection();

            if (!SubscriptionLock.IsOpen) { Log.Write("window test: stale and locked-layer checks not run (the DeepCarve subscription is closed)"); return; }
            if (ToolKit.Running || ToolCatalog.Active)
            {
                // started as a tool (dev.window-tests): every change waits for the tool, so that is what is checked
                reply = Ask("t2", new JObject { ["field"] = "size.w", ["value"] = "3" });
                line(Refused(reply) && (string)reply["error"] == WindowBridge.BusyWords, "while a tool runs, a change is refused with \"" + WindowBridge.BusyWords + "\"");
                rt.CreateSelection();
                reply = Ask("t2a", new JObject { ["field"] = "text.align", ["value"] = "force" });
                line(Refused(reply) && (string)reply["error"] == WindowBridge.BusyWords && text.Text.Story.Alignment == alignBefore, "while a tool runs, an alignment change is refused, nothing changed");
                Log.Write("window test: stale and locked-layer checks not run (run the checks from Settings to include them)");
                return;
            }

            // a stale view: the edit was typed for the view of the curve, but the text is selected now
            var sel = WindowRead.Read();
            w.Book.Add(5, WindowRead.SelectionKey(sel, doc));
            w.Book.AddShapes(5, WindowRead.ShapesKey(sel));
            var r2 = app.CreateShapeRange(); r2.Add(text); r2.CreateSelection();
            double textBefore = text.SizeWidth;
            reply = Ask("t3", new JObject { ["field"] = "size.w", ["value"] = "3", ["seq"] = 5 });
            line(Refused(reply) && (bool?)reply["stale"] == true, "an edit typed for other shapes is refused as stale");
            line(Math.Abs(text.SizeWidth - textBefore) < 0.001, "stale: nothing changed");
            var staleAlign = text.Text.Story.Alignment;
            reply = Ask("t3a", new JObject { ["field"] = "text.align", ["value"] = "force", ["seq"] = 5 });
            line(Refused(reply) && (bool?)reply["stale"] == true && text.Text.Story.Alignment == staleAlign, "stale: an alignment typed for other shapes is refused, nothing changed");

            // a locked layer
            var locked = doc.ActivePage.CreateLayer("DeepCarve test locked");
            var lockedText = locked.CreateArtisticText(4, 9, "SMITH", Font: "Arial", Size: 36);
            var s = locked.CreateRectangle2(1, 9, 2, 1);
            var r3 = app.CreateShapeRange(); r3.Add(s); r3.CreateSelection();
            locked.Editable = false;
            if (WindowRead.Read().Count == 0) { line(false, "locked layer: the shape could not stay selected"); return; }
            double lockedBefore = s.SizeWidth;
            reply = Ask("t4", new JObject { ["field"] = "size.w", ["value"] = "3" });
            line(Refused(reply) && (string)reply["error"] == WindowBridge.LockedWords, "a change on a locked layer is refused (\"" + WindowBridge.LockedWords + "\")");
            line(Math.Abs(s.SizeWidth - lockedBefore) < 0.001, "locked layer: nothing changed");

            // text on a locked layer: alignment is refused the same way
            // (selected while the layer can still be edited, then locked again, as the rectangle above)
            var r4 = app.CreateShapeRange(); r4.Add(lockedText);
            locked.Editable = true; r4.CreateSelection(); locked.Editable = false;
            var lockedSel = WindowRead.Read();
            if (lockedSel.Count != 1 || lockedSel.Kind != WindowKinds.Text) { line(false, "locked layer: the text could not stay selected"); return; }
            var lockedAlign = lockedText.Text.Story.Alignment;
            reply = Ask("t4a", new JObject { ["field"] = "text.align", ["value"] = "force" });
            line(Refused(reply) && (string)reply["error"] == WindowBridge.LockedWords && lockedText.Text.Story.Alignment == lockedAlign,
                "alignment on a locked layer is refused (\"" + WindowBridge.LockedWords + "\"), nothing changed");
        }

        private static Shape Also(this Shape s, Action<Shape> a) { a(s); return s; }

        // calls WindowPanel's "set" the way the page does (seq left out: no stale check here)
        private sealed class PageCalls
        {
            public void Set(string field, string value, bool keep) =>
                new WindowPanel().Handle("set", new JObject { ["field"] = field, ["value"] = value, ["keep"] = keep, ["anchor"] = 4 });
        }
    }
}
