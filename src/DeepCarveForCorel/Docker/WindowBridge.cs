using System;
using System.Linq;
using System.Threading.Tasks;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The DeepCarve window's message routing (build plan 4.1-4.3), the same "call" / "reply" shape as the Tools docker.
    ///
    /// Page to host:
    ///   {type:"ready"}                                   -> start, subscription, then the first view
    ///   {type:"tab", kind, tab}                          -> the slow checks (patch) for that tab
    ///   {type:"call", id, panel, action, args}           -> {type:"reply", id, ok, result | error, stop, stale, locked}
    ///        panel "win": WindowPanel (start, set, run, remember, fonts, styles, order, openOrders, openBuilder)
    ///        panel "fills" | "panels": the Tools docker's panels, only the actions on WindowAllow's list
    ///   {type:"signIn"}
    ///   {type:"focus", on}                               -> the page got / lost the keyboard (WindowWatch refresh)
    ///   {type:"update", act}                             -> the update note: install | later | notes | cancel (UpdateService)
    /// Host to page also: {type:"update", state, version, notes, message, percent} (owner, 2026-12-09)
    ///
    /// Every change: the subscription must be open (else "Locked"), args.seq must not be for other shapes than the newest
    /// view shows or than are selected now (else "Selection changed; not applied"), no other change may be running (else
    /// "Wait: DeepCarve is busy"), a change to the selected shapes is refused on a locked shape or layer, and it runs as the
    /// window's own change (WindowWatch echo guard) with one log line. The remembered choices on WindowAllow.AnyTime need
    /// no open drawing and are allowed with a locked-layer shape picked; only the this-PC ones (WindowAllow.ThisPcOnly)
    /// also skip the subscription (owner, Q6). Every handler is wrapped: a failure is logged and answered with ok:false.
    /// </summary>
    internal static class WindowBridge
    {
        public static void Handle(WindowDocker w, string text)
        {
            // crash review 2026-12-09 (0.1.5): the page's message runs whole inside one catch, so no error in it can end CorelDRAW
            try { HandleNow(w, text); }
            catch (Exception ex) { CrashGuard.Caught("window: a page message", ex, w); }
        }

        private static void HandleNow(WindowDocker w, string text)
        {
            JObject msg;
            try { msg = JObject.Parse(text); } catch { return; }
            switch (msg["type"]?.Type == JTokenType.String ? (string)msg["type"] : null)
            {
                case "ready": w.PageReady(); return;
                case "tab": w.PageTab((string)msg["kind"], (string)msg["tab"]); return;
                case "signIn": SubscriptionLock.SignIn(); return;
                // the page got or lost the keyboard: while it has it, the window refreshes even with the Text tool in hand
                case "focus": w.PageHasKeyboard = msg["on"]?.Type == JTokenType.Boolean && (bool)msg["on"]; if (w.PageHasKeyboard) WindowWatch.Wake(); return;
                case "call": Call(w, msg); return;
                // the update note's buttons (owner, 2026-12-09): Update, Later, What's new, Cancel update
                case "update": Updates.UpdateService.PageAction((string)msg["act"]); return;
            }
        }

        internal const string BusyWords = "Wait: DeepCarve is busy";
        internal const string LockedWords = "Locked layer: unlock it in CorelDRAW first.";
        internal const string ClickTwoPointsWords = "Click two points on the drawing";

        /// <summary>True when the call changes nothing (no subscription needed, no undo step, no refresh after).</summary>
        internal static bool ReadOnly(string panel, string action) =>
            panel == "win" && WindowPanel.ReadOnly.Contains(action);

        private static async void Call(WindowDocker w, JObject msg)
        {
            try { await CallAsync(w, msg); }
            catch (Exception ex) { CrashGuard.Caught("window: a page call", ex, w); }
        }

        private static async Task CallAsync(WindowDocker w, JObject msg)
        {
            var id = (string)msg["id"];
            var panelName = (string)msg["panel"];
            var action = (string)msg["action"];
            var args = msg["args"] as JObject ?? new JObject();
            bool readOnly = ReadOnly(panelName, action);
            // a remembered choice the owner wants changeable at any time (Q6): no open drawing needed, allowed on a locked
            // layer; the subscription is skipped only for this PC's own choices (the margins and Snap together are the shop's)
            bool anyTime = AnyTime(panelName, action, args);
            bool thisPcOnly = anyTime && ThisPcOnly(args);
            bool own = false;
            IDisposable active = null;
            IDisposable trail = null;
            try
            {
                if (panelName != "win" && !WindowAllow.IsPanelAction(panelName, action))
                    throw new ToolStop("The DeepCarve window can't do this.");
                if (!readOnly)
                {
                    if (!thisPcOnly && !SubscriptionLock.Open(out var why)) { w.Post(WindowMessages.Fail(id, why, stop: true, locked: true)); return; }
                    // one change at a time: a tool waiting for clicks or a question pumps messages, and a second change
                    // (a box's 1 s commit, another button) must not run inside it
                    if (w.CallRunning) { w.Post(WindowMessages.Fail(id, BusyWords, stop: true)); return; }
                    // nor inside a DeepCarve tool waiting for clicks or a dialog: its undo step is still open
                    if (ToolKit.Running || ToolCatalog.Active) { w.Post(WindowMessages.Fail(id, BusyWords, stop: true)); return; }
                    long? seq = args["seq"]?.Type == JTokenType.Integer ? (long?)args["seq"] : null;
                    // the selection NOW, not only the newest view: a click on another shape may not be refreshed yet
                    if (w.Book.StaleLive(seq, seq.HasValue ? WindowRead.ShapesKey() : null)) { w.Post(WindowMessages.Fail(id, WindowSeq.StaleWords, stop: true, stale: true)); return; }
                    if (!anyTime && ToolKit.App?.ActiveDocument == null)
                        throw new ToolStop("Open or start a drawing first.");
                    if (WindowPanel.TouchesSelection(panelName, action, args) && WindowRead.SelectionLocked())
                        throw new ToolStop(LockedWords);
                    own = true;
                    // crash review 2026-12-09 (0.1.5): the change is kept (CrashGuard: one log line, last-action-<pid>.txt);
                    // after the busy checks (review 2026-12-09): a refused change is not one that ran
                    trail = CrashGuard.Begin("window", panelName + "." + action);
                    w.CallRunning = true;
                    w.Busy = true;
                    WindowWatch.BeginOwn();
                    // a tool at work for the rest of DeepCarve (as the Tools docker's panels): face links and Place
                    // inscription wait while this call asks a question or waits for clicks (review 2026-12-07). After the
                    // busy checks above, so they still pass
                    active = ToolCatalog.BeginActive();
                }
                object result = panelName == "win"
                    ? new WindowPanel().Handle(action, args)
                    : Panel(w, panelName, action, args);
                if (result is Task task)
                {
                    // the Order tab: GetOrderAsync with its own 3 s timeout, awaited back on CorelDRAW's thread
                    await task;
                    result = task.GetType().GetProperty("Result")?.GetValue(task);
                }
                w.Post(WindowMessages.Reply(id, result));
                if (!readOnly) Log.Write("window: " + Describe(panelName, action, args) + " done");
            }
            catch (Exception ex)
            {
                var inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                bool stop = inner is ToolStop;
                if (!stop) { Log.Write("window: " + Describe(panelName, action, args) + " failed: " + inner); try { ToolKit.Redraw(); } catch { } }
                else if (!readOnly) Log.Write("window: " + Describe(panelName, action, args) + " refused: " + inner.Message);
                w.Post(WindowMessages.Fail(id, stop ? inner.Message : "This did not work: " + inner.Message, stop: stop));
            }
            finally
            {
                active?.Dispose();
                trail?.Dispose();
                if (own)
                {
                    w.CallRunning = false;
                    w.Busy = false;
                    WindowWatch.EndOwn();   // one refresh now; its own echo is ignored for 150 ms
                }
            }
        }

        /// <summary>
        /// True for a "set" of a remembered choice on WindowAllow.AnyTime: allowed with no drawing open and with a
        /// locked-layer shape picked (it is never a change to the selection, see TouchesSelection).
        /// </summary>
        internal static bool AnyTime(string panel, string action, JObject args)
        {
            if (panel != "win" || action != "set" || args == null) return false;
            return WindowAllow.IsAnyTime(SetField(args));
        }

        /// <summary>True when the "set" field is one remembered on this PC only (WindowAllow.ThisPcOnly): allowed while
        /// DeepCarve is Locked. Call only after <see cref="AnyTime"/> said true.</summary>
        internal static bool ThisPcOnly(JObject args) => args != null && WindowAllow.IsThisPcOnly(SetField(args));

        private static string SetField(JObject args)
        {
            var flipWay = args["value"]?.Type == JTokenType.String ? (string)args["value"] : null;
            return WindowContract.Field((string)args["field"], flipWay);
        }

        private static string Describe(string panel, string action, JObject args)
        {
            if (panel == "win" && action == "set") return "set " + (string)args["field"];
            if (panel == "win" && action == "run") return "run " + (string)args["tool"];
            return panel + "." + action;
        }

        // ------------------------------------------------------------------ the Tools docker's panels (allow-list only)

        private static object Panel(WindowDocker w, string panelName, string action, JObject args)
        {
            var panel = ToolPanels.Find(panelName) ?? throw new ToolStop("This is not available.");
            switch (panelName + "." + action)
            {
                case "fills.apply":
                case "fills.finish":
                case "fills.paint":
                case "fills.unpaint":
                    // from the window these act on the selection only: the "Whole page?" question can never come up here
                    ToolKit.Selection(1, "Select something first.");
                    break;
            }
            switch (panelName + "." + action)
            {
                case "fills.finish":
                    {
                        // a panel with the finish lock Locked: the finish goes on the whole panel, its lines and sections
                        if (WindowRead.Read().Kind == WindowKinds.Panel)
                            return WindowPanel.PanelFinish((string)args["finish"]);
                        return panel.Handle("finish", args);
                    }
                case "fills.paint":
                    {
                        // the page names a paint by its key (the paint's name)
                        var name = (string)args["name"] ?? (string)args["key"];
                        if (string.IsNullOrWhiteSpace(name)) return panel.Handle("unpaint", new JObject());
                        return panel.Handle("paint", new JObject { ["name"] = name });
                    }
                case "panels.space":
                    {
                        bool across = (string)args["dir"] != "down";
                        var a = new JObject { ["dir"] = across ? "across" : "down" };
                        var gap = args["gap"];
                        double g;
                        if (gap == null || gap.Type == JTokenType.Null || (gap.Type == JTokenType.String && string.IsNullOrWhiteSpace((string)gap)))
                            g = ToolSettings.Number(across ? PanelsSpacing.AcrossKey : PanelsSpacing.DownKey, 0);
                        else if (gap.Type == JTokenType.Float || gap.Type == JTokenType.Integer) g = (double)gap;
                        else if (!WindowUnits.TryParse((string)gap, WindowUnits.Inch, out g, out var error)) throw new ToolStop(error);
                        var bad = WindowUnits.Check(g, 0, 100, "gap", WindowUnits.Inch);
                        if (bad != null) throw new ToolStop(bad);
                        a["gap"] = g;
                        a["mode"] = (string)args["mode"] ?? PanelsSpacing.Mode(across);
                        return panel.Handle("space", a);
                    }
                case "panels.spread":
                    {
                        // Space between points waits for two clicks on the drawing: the page says so meanwhile (this
                        // instruction wins over "A DeepCarve tool is working", WindowDocker.PostBusy)
                        w.ClickBusy(ClickTwoPointsWords);
                        try { return panel.Handle("spread", args); }
                        finally { w.ClickBusy(null); }
                    }
                case "panels.rebuild":
                    {
                        // Rebuild panel (round 6, 2026-12-09; emblem plan 11.7): the Panel tab's values on the SELECTED panel,
                        // one undo step; the shop's saved options are left alone. The page sends it as the field panel.rebuild
                        // (the same work); this action is kept for the Panels list of the window's allowed actions
                        var note = PanelsRebuild.Rebuild(args["options"] as JObject, WindowQuiet.Undo("panel.rebuild"), out bool cancelled);
                        if (cancelled) return new { cancelled = true, note = "Nothing was changed." };
                        return new { changed = WindowAllow.Label("panel.rebuild"), note };
                    }
                case "panels.save":
                    {
                        // Save as shop standard (round 6, 2026-12-09): the Rebuild block's line values become the shop's saved
                        // panel options (what Build panel on the toolbar uses); the text and spacing settings are kept
                        var o = PanelsOptions.Saved();
                        var draft = PanelsRebuild.Apply(o, args["options"] as JObject, "rect");
                        o.Type = draft.Type; o.Hard = draft.Hard; o.Frost = draft.Frost; o.Bar = draft.Bar;
                        o.Scallop = draft.Scallop; o.Radius = draft.Radius; o.Filled = draft.Filled;
                        o.Check();
                        o.Save();
                        return new { changed = "Saved as shop standard", note = "Build panel on the toolbar now uses these panel lines." };
                    }
                case "panels.build":
                    {
                        // Edit Panel (the toolbar's Build panel): the Panels tab's saved options (the window edits them
                        // on its Size tab); the undo step and any question carry the window's name for the button
                        var a = (JObject)args.DeepClone();
                        if (!(a["options"] is JObject)) a["options"] = JObject.FromObject(PanelsOptions.Saved());
                        a["undoName"] = "Edit Panel";
                        return panel.Handle("build", a);
                    }
                default:
                    return panel.Handle(action, args);
            }
        }
    }
}
