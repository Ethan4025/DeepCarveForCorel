/* Stage tabs (owner, 2026-12-09), for the DeepCarve Orders docker and DeepCarve Files (ui/index.html).
   Each PC has its own stage tabs (Settings > Stage tabs; %LOCALAPPDATA%\DeepCarveForCorel\stage-tabs.json, shared by both
   programs on the PC). A stage tab is named by the user and linked to one step of DeepCarve's production Kanban; it lists
   only the line items at that step, one row each, with the files of the tab's buckets (document types) of the order.
   A file can be dragged out (to CorelDRAW, the desktop, a CAM program) or double-clicked to open; a file dropped on a
   line item goes into the tab's bucket of that order. Next moves a line item on to its next step, after a confirm (on
   since 2026-12-10). The list is read again on a timer and with Refresh.
   Host actions: getStageTabs, setStageTabs, stageSteps, stageDocTypes, stageList, stageOpen, stageUpload, stageAdvance,
   stageSignIn, stageSignOut (Production\StageBridge.cs); files are dragged out with dragOut { kind: "stagefile", ... }.
   The rules without the page are in ui/stage-model.js (DCStageModel), checked by ui/stage-selftest.js.
   app.js calls DCStageTabs.init(ctx) once: ctx = { send, setTab, currentTab, openSettings, files, hasHost }. */
window.DCStageTabs = (function () {
  "use strict";
  var M = window.DCStageModel, el = DCPage.el, closest = DCPage.closest;
  var $ = function (id) { return document.getElementById(id); };
  var HIDE_KEY = "dc.stage.hide.v1";
  var C = null;                                   // the page's ctx (app.js)
  var T = { info: null, settings: null, cur: null, res: null, key: "", at: 0, busy: false, seq: 0, timer: null, pick: null };
  var hidden = {};
  try { hidden = JSON.parse(localStorage.getItem(HIDE_KEY) || "{}") || {}; } catch (e) { hidden = {}; }

  function init(ctx) {
    C = ctx;
    $("stRefresh").addEventListener("click", function () { note(""); refresh(true); });
    $("stChips").addEventListener("click", function (e) {
      var c = closest(e.target, "[data-chip]"); if (!c || !T.cur) return;
      var k = T.cur + "|" + c.getAttribute("data-chip");
      if (hidden[k]) delete hidden[k]; else hidden[k] = 1;
      try { localStorage.setItem(HIDE_KEY, JSON.stringify(hidden)); } catch (x) { /* ignore */ }
      T.key = ""; draw(T.res);
    });
    $("stEmpty").addEventListener("click", function (e) {
      var a = closest(e.target, "[data-st-act]"); if (!a) return;
      var w = a.getAttribute("data-st-act");
      if (w === "retry") refresh(true);
      else if (w === "settings") C.openSettings("stagetabs");
      else if (w === "signin") signIn(T.settings && T.settings.server, function () { refresh(true); });
    });
    var list = $("stList");
    list.addEventListener("click", function (e) {
      var nb = closest(e.target, "[data-next]");
      if (nb) { e.preventDefault(); advance(nb.getAttribute("data-next")); return; }
      var ob = closest(e.target, "[data-open-order]");
      if (ob) { e.preventDefault(); openOrder(ob.getAttribute("data-open-order")); return; }
      var pb = closest(e.target, "[data-pick]");
      if (pb) { e.preventDefault(); pickDone(pb.getAttribute("data-pick")); }
    });
    list.addEventListener("dblclick", function (e) { var f = closest(e.target, ".st-file"); if (f) openFile(f); });
    list.addEventListener("keydown", function (e) {
      var f = closest(e.target, ".st-file"); if (f && e.key === "Enter") { e.preventDefault(); openFile(f); }
    });
    // a file from a Windows folder dropped on a line item: into the tab's bucket of that order
    var over = null;
    var clear = function () { if (over) over.classList.remove("drag-over"); over = null; };
    list.addEventListener("dragover", function (e) {
      e.preventDefault();
      var out = document.documentElement.classList.contains("dragging-out");     // the page's own file, on its way out
      if (e.dataTransfer) e.dataTransfer.dropEffect = out ? "none" : "copy";
      var r = out ? null : closest(e.target, ".st-row");
      if (r !== over) { clear(); over = r; if (r) r.classList.add("drag-over"); }
    });
    list.addEventListener("dragleave", function (e) { if (!e.relatedTarget || !list.contains(e.relatedTarget)) clear(); });
    list.addEventListener("drop", function (e) {
      e.preventDefault(); e.stopPropagation(); clear();
      if (document.documentElement.classList.contains("dragging-out")) return;
      dropped(closest(e.target, ".st-row"), e.dataTransfer && e.dataTransfer.files ? e.dataTransfer.files : []);
    });
    setInterval(tick, 1000);
    // the other program on this PC (the Orders docker or DeepCarve Files) may have changed the stage tabs: read them
    // again when this window is looked at again
    document.addEventListener("visibilitychange", function () { if (document.visibilityState === "visible") { reloadTabs(); tick(); } });
    window.addEventListener("focus", reloadTabs);
  }

  // The stage tabs again (at most every 3 s): the strip is rebuilt, a stage tab removed meanwhile goes to Orders, and a
  // list shown from another server than the one now chosen is read again.
  var lastReload = 0;
  function reloadTabs() {
    if (!C || !C.hasHost || Date.now() - lastReload < 3000) return;
    lastReload = Date.now();
    var before = JSON.stringify(T.settings || null);
    load().then(function () {
      if (JSON.stringify(T.settings || null) === before) return;
      var cur = C.currentTab();
      if (M.isStage(cur) && ids().indexOf(M.stageId(cur)) < 0) { C.setTab("orders", false, true); return; }
      if (T.cur) { T.key = ""; T.pick = null; show(T.cur); }
    });
  }

  // ---- the tab strip ------------------------------------------------------------------------------------------
  function load() {
    return C.send("getStageTabs", {}).then(function (res) {
      if (!res || res.error || !res.settings) { T.settings = T.settings || { server: "deepcarve", refreshSeconds: 60, tabs: [] }; buildStrip(); return; }
      T.info = res; T.settings = res.settings; buildStrip();
    });
  }
  function tabs() { return (T.settings && T.settings.tabs) || []; }
  function ids() { return tabs().map(function (t) { return t.id; }); }
  function tabById(id) { return tabs().filter(function (t) { return t.id === id; })[0] || null; }

  function buildStrip() {
    var strip = $("tabs");
    [].slice.call(strip.querySelectorAll('[data-tab^="st:"]')).forEach(function (b) { b.parentNode.removeChild(b); });
    var after = strip.querySelector('[data-tab="orders"]'), cur = C.currentTab();
    tabs().forEach(function (t) {
      var b = el("button", "st-tab", t.name); b.setAttribute("role", "tab");
      b.setAttribute("data-tab", M.tabOf(t.id));
      b.setAttribute("aria-selected", cur === M.tabOf(t.id) ? "true" : "false");
      b.title = "Line items at " + (t.stepName || "its step") + (T.settings.server === "beta" ? " (DeepCarve beta)" : "");
      strip.insertBefore(b, after ? after.nextSibling : strip.firstChild);
      after = b;
    });
  }

  // ---- one stage tab --------------------------------------------------------------------------------------------
  function show(id) {
    if (T.cur !== id) { T.cur = id; T.res = null; T.key = ""; T.at = 0; T.pick = null; $("stList").textContent = ""; note(""); }
    var t = tabById(id);
    $("stName").textContent = t ? t.name : "Stage tab";
    $("stStep").textContent = t && t.stepName ? "at " + t.stepName : "";
    $("stServer").hidden = !(T.settings && T.settings.server === "beta");
    $("stServer").textContent = "beta.deepcarve.online";
    // a list read from the other server (Settings was switched): not shown, nor acted on, until it is read again
    if (T.res && T.res.server && T.settings && T.res.server !== T.settings.server) { T.res = null; T.key = ""; $("stList").textContent = ""; }
    if (!T.res) showMessage({ title: "Reading the stage", text: "", act: null });
    refresh(false);
  }
  function hide() { T.cur = null; T.pick = null; }
  function visible() { return !!T.cur && !$("mod-stage").hidden && document.visibilityState !== "hidden"; }

  function refresh(fresh) {
    if (!T.cur) return;
    if (T.busy) { if (fresh) T.again = true; return; }       // asked while a read is out (after Next or an upload): read once more after it
    var id = T.cur, seq = ++T.seq;
    T.busy = true; $("stRefresh").disabled = true;
    C.send("stageList", { tabId: id, fresh: !!fresh }).then(function (res) {
      T.busy = false; $("stRefresh").disabled = false;
      if (T.again) { T.again = false; refresh(true); return; }
      if (T.cur !== id || seq !== T.seq) return;
      T.at = Date.now();
      if (!res || res.error && res.ok === undefined) res = { ok: false, code: "error", error: (res && res.error) || "No answer." };
      draw(res);
      if (res.ok && res.note) note(res.note, true);
      tick();
    });
  }
  // every second: the "updated ... ago" words; the list again every refreshSeconds while the tab is on screen
  function tick() {
    if (!T.cur) return;
    // owner, 2026-12-10: no "updated ... ago" counter; the list is read again in the background
    var every = Math.max(15, (T.settings && T.settings.refreshSeconds) || 60) * 1000;
    if (visible() && !T.busy && !T.pick && T.at && Date.now() - T.at >= every
        && !document.documentElement.classList.contains("dragging-out")) refresh(false);
  }

  function draw(res) {
    T.res = res;
    if (!res) return;
    var t = tabById(T.cur);
    if (res.ok) {
      $("stName").textContent = (res.tab && res.tab.name) || (t && t.name) || "";
      $("stStep").textContent = res.step ? "at " + res.step.name + " · " + (res.rows || []).length : "";
      $("stServer").hidden = res.server !== "beta";
      $("stServer").textContent = res.site || "";
    }
    drawChips(res.ok ? (res.tab && res.tab.buckets) || [] : (t && t.buckets) || []);
    var key = M.listKey(res) + "|" + hiddenKey();
    if (key === T.key) return;
    T.key = key;
    var msg = M.messageFor(res, { site: res.site, stepName: t && t.stepName });
    var list = $("stList"), top = list.scrollTop;
    list.textContent = "";
    if (msg) { showMessage(msg); return; }
    $("stEmpty").hidden = true;
    var shown = shownBuckets(res.tab.buckets || []), frag = document.createDocumentFragment();
    (res.rows || []).forEach(function (r) { frag.appendChild(rowEl(M.rowModel(r, shown), res)); });
    list.appendChild(frag);
    list.scrollTop = top;
  }
  function hiddenKey() { return Object.keys(hidden).filter(function (k) { return T.cur && k.indexOf(T.cur + "|") === 0; }).sort().join(","); }
  function shownBuckets(buckets) { return buckets.filter(function (b) { return !hidden[T.cur + "|" + b.name]; }); }
  function drawChips(buckets) {
    var box = $("stChips"); box.textContent = "";
    box.hidden = !buckets.length;
    buckets.forEach(function (b) {
      var on = !hidden[T.cur + "|" + b.name], c = el("button", "st-chip" + (on ? " on" : ""), b.name);
      c.type = "button"; c.setAttribute("data-chip", b.name); c.setAttribute("aria-pressed", on ? "true" : "false");
      c.title = on ? "Hide this bucket's files" : "Show this bucket's files";
      box.appendChild(c);
    });
  }
  function showMessage(msg) {
    var box = $("stEmpty"); box.textContent = ""; box.hidden = false;
    box.appendChild(el("h2", null, msg.title));
    if (msg.text) box.appendChild(el("p", null, msg.text));
    if (msg.act) { var b = el("button", "link", msg.actLabel); b.type = "button"; b.setAttribute("data-st-act", msg.act); box.appendChild(b); }
  }

  function rowEl(m, res) {
    var r = el("div", "st-row" + (m.blocked ? " blocked" : ""));
    r.setAttribute("data-row", m.id); r.setAttribute("data-order", m.order);
    var l1 = el("div", "l1");
    var li = el("button", "link st-li", m.lineItem); li.type = "button"; li.setAttribute("data-open-order", m.order);
    li.title = "Open order " + m.order; l1.appendChild(li);
    if (m.family) l1.appendChild(el("span", "st-fam", m.family));
    if (m.blocked) { var bl = el("span", "st-blocked", "Blocked"); bl.title = "DeepCarve shows this line item as blocked"; l1.appendChild(bl); }
    l1.appendChild(el("span", "spacer"));
    if (m.days.short) { var d = el("span", "st-days", m.days.short); d.title = m.days.long; l1.appendChild(d); }
    var arm = T.armed === m.id;
    var nb = el("button", (arm ? "btn-navy" : "btn-sec") + " small st-next", arm ? "Confirm" : "Next"); nb.type = "button";
    nb.setAttribute("data-next", m.id);
    if (!res.canAdvance) { nb.disabled = true; nb.title = res.advanceNote || "Moving to the next step is not available yet."; }
    else nb.title = arm ? "Click again to move it to its next step" + (res.site ? " on " + res.site : "") : "Move to its next step (DeepCarve knows which: each line item follows its own workflow)";
    l1.appendChild(nb);
    r.appendChild(l1);
    if (m.line2) { var l2 = el("div", "l2", m.line2); l2.title = m.line2; r.appendChild(l2); }
    if (m.docsError) r.appendChild(el("div", "st-warn", m.docsError));
    m.buckets.forEach(function (b) {
      var g = el("div", "st-bucket");
      g.appendChild(el("span", "st-bname", b.bucket));
      if (b.missing) g.appendChild(el("span", "st-none", "not in this order's documents"));
      else if (!b.files.length) g.appendChild(el("span", "st-none", "none"));
      b.files.forEach(function (f) {
        var s = el("span", "st-file", f.name);
        s.draggable = true; s.tabIndex = 0;
        s.setAttribute("data-drag-kind", "stagefile");
        s.setAttribute("data-order", m.order); s.setAttribute("data-bucket", b.bucket); s.setAttribute("data-file", f.id);
        s.title = f.name + (f.size ? " (" + M.sizeText(f.size) + ")" : "") + "\nDrag it out (onto the drawing, the desktop or another program), or double-click to open it.";
        g.appendChild(s);
      });
      r.appendChild(g);
    });
    if (T.pick && T.pick.order === m.order && T.pick.row === m.id) r.appendChild(pickEl(T.pick));
    return r;
  }

  // ---- files: open, drag out, drop in --------------------------------------------------------------------------------
  // with the server of the list shown: the host refuses when Settings has switched to the other server since
  function fileArgs(f) {
    return { server: T.res && T.res.server, tabId: T.cur, order: f.getAttribute("data-order"), bucket: f.getAttribute("data-bucket"), fileId: f.getAttribute("data-file") };
  }
  // app.js's dragstart asks for this when a stage file is dragged out
  function dragPayload(src) { var a = fileArgs(src); a.kind = "stagefile"; return a; }
  function openFile(f) {
    if (!C.hasHost) { note("Files open in the DeepCarve Orders docker and in DeepCarve Files, not in the browser preview."); return; }
    note("Opening " + f.textContent + " ...");
    C.send("stageOpen", fileArgs(f)).then(function (res) {
      if (!res || res.error) { note((res && res.error) || "The file could not be opened.", true); return; }
      note(res.shownInFolder ? "Shown in its folder: Windows opens this kind of file there." : res.downloaded ? "Downloaded and opened." : "Opened.");
      if (res.renamed) note("Opened " + String(res.file).split("\\").pop() + ": the file of that name on this PC is not DeepCarve's copy (changed here?), so it was kept as it is.");
    });
  }
  function dropped(row, files) {
    if (!T.res || !T.res.ok) return;
    if (!row) { note("Drop the file on a line item."); return; }
    if (!files.length) { note("Drag a file from a Windows folder or the desktop onto the line item."); return; }
    if (files.length > 1) { note("Drag one file at a time."); return; }
    var file = files[0], order = row.getAttribute("data-order"), id = row.getAttribute("data-row");
    var d = M.dropDecision(T.res.tab && T.res.tab.buckets);
    if (d.kind === "none") { note("This tab has no bucket for files. Choose one in Settings > Stage tabs.", true); return; }
    if (d.kind === "direct") {
      if (!window.confirm(M.uploadQuestion(file.name, d.bucket, order, T.res.site))) return;
      upload(file, order, d.bucket);
      return;
    }
    T.pick = { row: id, order: order, file: file, buckets: d.buckets, site: T.res.site };
    T.key = ""; draw(T.res);
  }
  function pickEl(p) {
    var box = el("div", "st-pick");
    box.appendChild(el("span", "st-pick-q", "Upload " + p.file.name + (p.site ? " (on " + p.site + ")" : "") + " to:"));
    p.buckets.forEach(function (b) { var x = el("button", "btn-sec small", b); x.type = "button"; x.setAttribute("data-pick", b); box.appendChild(x); });
    var c = el("button", "link", "Cancel"); c.type = "button"; c.setAttribute("data-pick", ""); box.appendChild(c);
    return box;
  }
  function pickDone(bucket) {
    var p = T.pick; T.pick = null; T.key = ""; draw(T.res);
    if (p && bucket) upload(p.file, p.order, bucket);
  }
  function upload(file, order, bucket) {
    if (!C.hasHost) { note("Uploading works in the DeepCarve Orders docker and in DeepCarve Files, not in the browser preview."); return; }
    note("Uploading " + file.name + " to " + bucket + " ...");
    C.send("stageUpload", { server: T.res && T.res.server, tabId: T.cur, order: order, bucket: bucket }, file).then(function (res) {
      if (!res || !res.ok) { note((res && res.error) || "The file was not uploaded.", true); if (res && res.code === "switched") reloadSoon(); return; }
      note(res.message || "Uploaded.");
      refresh(true);
    });
  }

  // ---- Next ---------------------------------------------------------------------------------------------------------
  function advance(id) {
    var res = T.res; if (!res || !res.ok) return;
    var row = (res.rows || []).filter(function (r) { return r.id === id; })[0]; if (!row) return;
    var args = M.advanceArgs(res, row, T.cur);
    if (!args) { note(res.advanceNote || "Moving to the next step is not available here. Move it on the Kanban in DeepCarve.", true); return; }
    if (!C.hasHost) { note("Next works in the DeepCarve Orders docker and in DeepCarve Files, not in the browser preview."); return; }
    if (moving[id]) return;                                            // one call per line item at a time
    // owner, 2026-12-10: no question box; the button turns into Confirm and a second click moves the item
    if (T.armed !== id) {
      T.armed = id; clearTimeout(armTimer);
      armTimer = setTimeout(function () { if (T.armed === id) { T.armed = null; if (T.res) { T.key = ""; draw(T.res); } } }, 6000);
      T.key = ""; draw(res);
      if (res.step && res.step.requireSignoff) note("This step needs a sign-off: if DeepCarve refuses, move it on the Kanban in DeepCarve.");
      return;
    }
    T.armed = null; clearTimeout(armTimer);
    moving[id] = 1;
    note("Moving " + row.lineItem + " ...");
    C.send("stageAdvance", args).then(function (a) {
      delete moving[id];
      var o = M.advanceOutcome(a, row);
      if (o.moved && T.res === res) {                                  // the row leaves the tab at once; the new list confirms it
        res.rows = res.rows.filter(function (r) { return r.id !== id; });
        T.key = ""; draw(res);
      }
      note(o.text, o.warn);
      if (o.reload) reloadSoon();
      if (o.refresh) refresh(true);
    }, function () { delete moving[id]; note("No answer for " + row.lineItem + ". The list was refreshed: look before pressing Next again.", true); refresh(true); });
  }
  var moving = {}, armTimer = 0;
  // the order's own screen (Orders tab), when the order is in this app's list
  function openOrder(order) {
    if (!order) return;
    if (!C.openOrder || !C.openOrder(order)) note("Order " + order + " is not in this app's Orders list" + (T.res && T.res.site ? " (this tab reads " + T.res.site + ")" : "") + ", so its order screen cannot be opened here.");
  }

  function reloadSoon() { lastReload = 0; reloadTabs(); }
  function note(text, warn) {
    var n = $("stMsg"); n.textContent = text || ""; n.hidden = !text; n.classList.toggle("warn", !!warn);
  }
  function signIn(server, then) {
    C.send("stageSignIn", { server: server || "deepcarve" }).then(function (res) {
      if (res && res.error && !res.cancelled) note(res.error, true);
      if (then) then(res);
    });
  }

  // ---- Settings > Stage tabs --------------------------------------------------------------------------------------
  var E = null;                                   // the editor: { server, refresh, rows, steps, stepsRes, types, typesRes, open }
  function fillSettings() {
    var box = $("stSet"); if (!box) return;
    box.textContent = "";
    box.appendChild(el("p", "note", "Reading the stage tabs ..."));
    load().then(function () {
      var s = T.settings || { server: "deepcarve", refreshSeconds: 60, tabs: [] };
      E = { server: s.server || "deepcarve", refresh: s.refreshSeconds || 60, open: {}, steps: null, stepsRes: null, types: null, typesRes: null,
            loadProblem: (T.info && T.info.loadProblem) || null,
            rows: (s.tabs || []).map(function (t) { return { id: t.id, name: t.name, stepId: t.stepId || null, stepServer: t.stepServer || null, stepName: t.stepName || null,
              buckets: (t.buckets || []).map(function (b) { return { name: b.name, key: b.key || null }; }) }; }) };
      drawSettings(); readServer();
    });
  }
  function readServer() {
    var server = E.server;
    E.steps = null; E.stepsRes = null; E.types = null; E.typesRes = null; drawSettings();
    C.send("stageSteps", { server: server }).then(function (res) {
      if (!E || E.server !== server) return;
      E.stepsRes = res || { ok: false, error: "No answer." }; E.steps = res && res.ok ? res.steps : null; drawSettings();
      if (!res || !res.ok) return;
      C.send("stageDocTypes", { server: server }).then(function (t) {
        if (!E || E.server !== server) return;
        E.typesRes = t || { ok: false, error: "No answer." }; E.types = t && t.ok ? t.groups : null; drawSettings();
      });
    });
  }
  function opt(sel, value, text, on) { var o = el("option", null, text); o.value = value; if (on) o.selected = true; sel.appendChild(o); }
  function drawSettings() {
    var box = $("stSet"); if (!box || !E) return;
    var focus = document.activeElement && box.contains(document.activeElement) ? document.activeElement.getAttribute("data-st-focus") : null;
    box.textContent = "";
    var site = E.server === "beta" ? "beta.deepcarve.online" : "deepcarve.online";

    var r1 = el("div", "st-set-line");
    r1.appendChild(el("span", "f-label", "Production stages from"));
    var sel = el("select", "ts-input"); sel.setAttribute("data-st", "server"); sel.setAttribute("data-st-focus", "server");
    opt(sel, "deepcarve", "DeepCarve", E.server !== "beta"); opt(sel, "beta", "DeepCarve beta", E.server === "beta");
    r1.appendChild(sel); box.appendChild(r1);

    var r2 = el("div", "st-set-line"), sr = E.stepsRes;
    var state = !sr ? "Checking " + site + " ..." : sr.ok ? "Signed in to " + site + "." : sr.code === "signed-out" ? "Not signed in to " + site + "." : (sr.error || "");
    r2.appendChild(el("span", "note st-set-state" + (sr && !sr.ok ? " warn" : ""), state));
    if (sr && sr.code === "signed-out") { var si = el("button", "btn-sec small", "Sign in"); si.type = "button"; si.setAttribute("data-st", "signin"); r2.appendChild(si); }
    if (sr && sr.ok && E.server === "beta") { var so = el("button", "link", "Sign out"); so.type = "button"; so.setAttribute("data-st", "signout"); r2.appendChild(so); }
    box.appendChild(r2);
    if (E.server === "beta") box.appendChild(el("p", "note", "Only the stage tabs use DeepCarve beta, with its own sign-in. Orders, proofs and everything else stay on DeepCarve."));
    else if (sr && sr.code === "no-kanban") box.appendChild(el("p", "note warn", "The production Kanban is only on DeepCarve beta for now: choose \"DeepCarve beta\" above to list its steps and document types."));
    if (E.loadProblem) box.appendChild(el("p", "note warn", E.loadProblem));

    var r3 = el("label", "field inline st-set-line");
    r3.appendChild(el("span", "f-label", "Refresh every"));
    var ri = el("input"); ri.type = "number"; ri.min = 15; ri.max = 900; ri.step = 5; ri.value = E.refresh; ri.setAttribute("data-st", "refresh"); ri.setAttribute("data-st-focus", "refresh");
    r3.appendChild(ri); r3.appendChild(el("span", "unit", "s")); box.appendChild(r3);

    box.appendChild(el("p", "set-sub", "Tabs on this PC"));
    if (!E.rows.length) box.appendChild(el("p", "note", "No stage tabs yet. Add one for each step you work at, such as Plotting or Etching."));
    E.rows.forEach(function (t, i) { box.appendChild(tabEditor(t, i)); });

    var acts = el("div", "set-acts st-set-acts");
    var add = el("button", "btn-sec small", "Add tab"); add.type = "button"; add.setAttribute("data-st", "add"); acts.appendChild(add);
    var sv = el("button", "btn-navy small", "Save"); sv.type = "button"; sv.setAttribute("data-st", "save"); acts.appendChild(sv);
    box.appendChild(acts);
    var n = el("p", "note", E.saved || ""); n.id = "stSetNote"; n.hidden = !E.saved; box.appendChild(n);
    if (focus) { var f = box.querySelector('[data-st-focus="' + focus + '"]'); if (f) { f.focus(); if (f.setSelectionRange && f.type === "text") f.setSelectionRange(f.value.length, f.value.length); } }
  }
  function tabEditor(t, i) {
    var row = el("div", "st-set-tab"); row.setAttribute("data-i", i);
    var top = el("div", "st-set-top");
    var name = el("input", "ts-input wide"); name.type = "text"; name.maxLength = 40; name.value = t.name || ""; name.placeholder = "Tab name";
    name.setAttribute("data-st", "name"); name.setAttribute("data-st-focus", "name" + i); name.setAttribute("aria-label", "Tab name");
    top.appendChild(name);
    var up = el("button", "icon-btn", "↑"); up.type = "button"; up.title = "Move left"; up.setAttribute("data-st", "up"); up.disabled = i === 0; top.appendChild(up);
    var dn = el("button", "icon-btn", "↓"); dn.type = "button"; dn.title = "Move right"; dn.setAttribute("data-st", "down"); dn.disabled = i === E.rows.length - 1; top.appendChild(dn);
    var rm = el("button", "link", "Remove"); rm.type = "button"; rm.setAttribute("data-st", "remove"); top.appendChild(rm);
    row.appendChild(top);

    var line = el("div", "st-set-line");
    line.appendChild(el("span", "f-label", "Step"));
    var sel = el("select", "ts-input"); sel.setAttribute("data-st", "step"); sel.setAttribute("aria-label", "Kanban step");
    var steps = E.steps || [], found = false;
    opt(sel, "", "Choose a step", !t.stepId && !t.stepName);
    steps.forEach(function (s) {
      // an id counts only on the server it was chosen on; otherwise the step is found by its name
      var on = t.stepId && t.stepServer === E.server ? s.id === t.stepId : !!t.stepName && s.name.toLowerCase() === String(t.stepName).toLowerCase();
      if (on) found = true;
      opt(sel, s.id, s.name, on);
    });
    if (!found && t.stepName) opt(sel, "keep", t.stepName + (E.steps ? " (not found)" : ""), true);
    line.appendChild(sel);
    row.appendChild(line);

    var bl = el("div", "st-set-line");
    bl.appendChild(el("span", "f-label", "Buckets"));
    bl.appendChild(el("span", "st-set-bk", t.buckets.length ? t.buckets.map(function (b) { return b.name; }).join(", ") : "none"));
    var bb = el("button", "link", E.open[i] ? "Done" : "Choose"); bb.type = "button"; bb.setAttribute("data-st", "buckets"); bl.appendChild(bb);
    row.appendChild(bl);
    if (E.open[i]) row.appendChild(bucketPicker(t, i));
    return row;
  }
  function bucketPicker(t, i) {
    var box = el("div", "st-set-pick");
    var on = function (name) { return t.buckets.some(function (b) { return b.name.toLowerCase() === String(name).toLowerCase(); }); };
    var groups = E.types ? E.types.slice() : [];
    var listed = {};
    groups.forEach(function (g) { (g.types || []).forEach(function (x) { listed[x.name.toLowerCase()] = 1; }); });
    var extra = t.buckets.filter(function (b) { return !listed[b.name.toLowerCase()]; });
    if (extra.length) groups.push({ category: "Chosen before", types: extra });
    if (!E.types) box.appendChild(el("p", "note", E.typesRes ? (E.typesRes.error || "The document types could not be read.") + " Type a bucket name below."
                                                               : E.stepsRes && E.stepsRes.code === "no-kanban" ? "Choose \"DeepCarve beta\" above first to list the document types, or type a bucket name below."
                                                               : E.stepsRes && !E.stepsRes.ok ? "Sign in first to list the document types, or type a bucket name below." : "Reading the document types ..."));
    groups.forEach(function (g) {
      box.appendChild(el("p", "st-set-cat", g.category));
      (g.types || []).forEach(function (x) {
        var l = el("label", "opt st-set-bucket"), c = el("input"); c.type = "checkbox"; c.checked = on(x.name);
        c.setAttribute("data-st", "bucket"); c.setAttribute("data-name", x.name); if (x.key) c.setAttribute("data-key", x.key);
        l.appendChild(c); l.appendChild(el("span", null, x.name)); box.appendChild(l);
      });
    });
    // owner, 2026-12-10: "add another document type should give a list of document types from DeepCarve": the checkboxes
    // above ARE DeepCarve's list; a name is typed only while that list could not be read
    if (E.types) return box;
    var addRow = el("div", "st-set-line");
    var inp = el("input", "ts-input wide"); inp.type = "text"; inp.maxLength = 80; inp.placeholder = "Document type name"; inp.setAttribute("data-st", "bucketName");
    inp.setAttribute("data-st-focus", "bn" + i);
    addRow.appendChild(inp);
    var ab = el("button", "btn-sec small", "Add"); ab.type = "button"; ab.setAttribute("data-st", "bucketAdd"); addRow.appendChild(ab);
    var rb = el("button", "link", "Read the list again"); rb.type = "button"; rb.setAttribute("data-st", "typesAgain"); addRow.appendChild(rb);
    box.appendChild(addRow);
    return box;
  }
  function settingsEvent(e) {
    if (!E) return;
    var x = closest(e.target, "[data-st]"); if (!x) return;
    var w = x.getAttribute("data-st"), tr = closest(x, ".st-set-tab"), i = tr ? +tr.getAttribute("data-i") : -1, t = i >= 0 ? E.rows[i] : null;
    if (e.type === "input") {
      if (w === "name" && t) t.name = x.value;
      if (w === "refresh") E.refresh = +x.value || 60;
      return;
    }
    if (e.type === "change") {
      if (w === "server") { E.server = x.value; M.switchServer(E.rows, E.server); readServer(); return; }
      if (w === "step" && t) {
        if (x.value === "keep") return;
        var s = (E.steps || []).filter(function (y) { return y.id === x.value; })[0];
        t.stepId = s ? s.id : null; t.stepServer = s ? E.server : null; t.stepName = s ? s.name : null;
        if (s && !String(t.name || "").trim()) t.name = s.name;
        drawSettings(); return;
      }
      if (w === "bucket" && t) {
        var nm = x.getAttribute("data-name");
        t.buckets = t.buckets.filter(function (b) { return b.name.toLowerCase() !== nm.toLowerCase(); });
        if (x.checked) t.buckets.push({ name: nm, key: x.getAttribute("data-key") || null });
        drawSettings(); return;
      }
      return;
    }
    if (e.type === "keydown") {
      if (w === "bucketName" && e.key === "Enter") { e.preventDefault(); addBucket(t, x.value); }
      return;
    }
    // click
    if (w === "add") { E.rows.push({ id: "", name: "", stepId: null, stepName: null, buckets: [] }); E.open[E.rows.length - 1] = true; drawSettings(); }
    else if (w === "remove" && t) {
      if (!window.confirm("Remove the stage tab " + (t.name || "(no name)") + " from this PC? It goes when you press Save.")) return;
      E.rows.splice(i, 1); E.open = {}; drawSettings();
    }
    else if ((w === "up" || w === "down") && t) {
      var j = w === "up" ? i - 1 : i + 1; if (j < 0 || j >= E.rows.length) return;
      E.rows[i] = E.rows[j]; E.rows[j] = t; E.open = {}; drawSettings();
    }
    else if (w === "buckets") { E.open[i] = !E.open[i]; drawSettings(); }
    else if (w === "bucketAdd" && t) { var inp = tr.querySelector('[data-st="bucketName"]'); addBucket(t, inp ? inp.value : ""); }
    else if (w === "typesAgain") { readServer(); }
    else if (w === "signin") signIn(E.server, function () { readServer(); });
    else if (w === "signout") {
      C.send("stageSignOut", { server: E.server }).then(function (res) { if (res && res.error) { E.saved = res.error; } readServer(); });
    }
    else if (w === "save") save();
  }
  function addBucket(t, name) {
    name = String(name || "").trim(); if (!t || !name) return;
    if (!t.buckets.some(function (b) { return b.name.toLowerCase() === name.toLowerCase(); })) t.buckets.push({ name: name, key: null });
    drawSettings();
  }
  function save() {
    var bad = E.rows.filter(function (t) { return !String(t.name || "").trim(); });
    if (bad.length && !window.confirm("A tab without a name is left out. Save anyway?")) return;
    C.send("setStageTabs", { settings: M.settingsOut(E.server, E.refresh, E.rows) }).then(function (res) {
      if (!res || !res.settings) { E.saved = (res && res.error) || "The stage tabs could not be saved."; drawSettings(); return; }
      T.info = res; T.settings = res.settings; T.key = ""; E.loadProblem = null;
      E.rows = res.settings.tabs.map(function (t) { return { id: t.id, name: t.name, stepId: t.stepId || null, stepServer: t.stepServer || null, stepName: t.stepName || null,
        buckets: (t.buckets || []).map(function (b) { return { name: b.name, key: b.key || null }; }) }; });
      E.refresh = res.settings.refreshSeconds; E.server = res.settings.server; E.open = {};
      E.saved = "Saved. The tabs are next to Orders.";
      buildStrip(); drawSettings();
      var cur = C.currentTab();
      if (M.isStage(cur) && ids().indexOf(M.stageId(cur)) < 0) C.setTab("orders", false, true);
      else if (T.cur) { T.res = null; T.pick = null; }      // the next look at the tab reads it with the new settings
    });
  }
  function wireSettings() {
    var box = $("stSet"); if (!box) return;
    ["click", "change", "input", "keydown"].forEach(function (k) { box.addEventListener(k, settingsEvent); });
  }

  return {
    init: function (ctx) { init(ctx); wireSettings(); },
    load: load, ids: ids, show: show, hide: hide, refresh: refresh, dragPayload: dragPayload, note: note, fillSettings: fillSettings
  };
})();
