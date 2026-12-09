/* DeepCarve Settings docker: the Shop setup file rows (.dcsetup: save, load, apply, put back) on the Shop tab. Moved out
   of settings.js (2026-12-07); loaded before it (settings.html). settings.js calls DCSettings.shopSetup(kit) once with
   its shared helpers (kit.list() is the toolSettings.list answer read last) and gets back shopSetupRows and the button
   actions. Host messages are listed at the top of settings.js. */
(function () {
  "use strict";
  var NS = window.DCSettings = window.DCSettings || {};

  NS.shopSetup = function (k) {
    var $ = k.$, el = k.el, btn = k.btn, send = k.send, load = k.load, render = k.render, shopState = k.shopState,
        baseRow = k.baseRow, nameEl = k.nameEl;

    function fmtDate(d) {
      if (!d) return "";
      var t = new Date(d);
      if (isNaN(t.getTime())) return String(d);
      if (/^\d{4}-\d{2}-\d{2}$/.test(String(d))) t = new Date(String(d) + "T12:00:00");
      try { return t.toLocaleDateString("en-US", { month: "long", day: "numeric", year: "numeric" }); } catch (e) { return String(d); }
    }

    // ---- Shop setup file (.dcsetup) -----------------------------------------------------------------
    var SETUP = { pending: null, note: null, bad: false, busy: false };
    function shopSetupRows(ctx) {
      var rows = [];
      var r = baseRow(ctx, null, "block", "shop setup file save or load the shop setup dcsetup save load export import another pc copy backup put back undo company download");
      r.id = "setupRow";
      r.appendChild(nameEl("Save or load", null,
        "All of the shop's settings in one .dcsetup file. Never your sign-in, window places, recent files or records; folders inside your Windows user folder are left out.", ctx, null));
      var acts = el("div", "sd-acts");
      var sv = btn("btn-sec small", "Save shop setup", { id: "setupSave", title: "Writes one .dcsetup file with this shop's settings" });
      var ld = btn("btn-sec small", "Load shop setup", { id: "setupLoad", title: "Reads a .dcsetup file and shows what it changes before anything is changed" });
      sv.disabled = ld.disabled = SETUP.busy;
      acts.appendChild(sv); acts.appendChild(ld); r.appendChild(acts);
      if (SETUP.pending) r.appendChild(setupConfirm(SETUP.pending));
      if (SETUP.note) { var n = el("p", "sd-note" + (SETUP.bad ? " bad" : " good"), SETUP.note); n.id = "setupNote"; r.appendChild(n); }
      rows.push(r);
      // put back the settings from before the last shop setup
      var L = k.list(), ss = L && L.shopSetup, backup = ss ? ss.backupDate : undefined;
      var u = baseRow(ctx, null, "block", "put back the settings from before undo backup shop setup restore copy");
      u.appendChild(nameEl("Undo a shop setup", null,
        "Each time a shop setup is loaded, the settings from before are saved first. Put back undoes only what the shop setup changed.", ctx, null));
      var ua = el("div", "sd-acts"), ub = btn("btn-sec small", "Put back the settings from before", { id: "setupUndo" });
      ub.disabled = backup === null || SETUP.busy;
      ua.appendChild(ub);
      if (backup || backup === null) ua.appendChild(el("span", "unit", backup ? "Copy from " + fmtDate(backup) : "No copy yet"));
      u.appendChild(ua);
      if (backup && ss.backupNote) u.appendChild(el("p", "sd-note", ss.backupNote));
      rows.push(u);
      return rows;
    }
    function setupConfirm(p) {
      var box = el("div", "sd-confirm"); box.id = "setupConfirm";
      box.appendChild(el("p", "c-title", p.file || "Shop setup"));
      var line = (p.date ? "Shop setup from " + fmtDate(p.date) + ": " : "This shop setup has ") +
        (p.count === 1 ? "1 setting." : (p.count || 0) + " settings.");
      if (p.changes != null) line += " " + (p.changes === 0 ? "None of them is different from this PC now." : p.changes === 1 ? "1 of them is different from this PC now." : p.changes + " of them are different from this PC now.");
      box.appendChild(el("p", null, line));
      (p.notes || []).forEach(function (t) { box.appendChild(el("p", null, String(t))); });
      if (shopState() !== "local" && p.shopWide !== 0)
        box.appendChild(el("p", "sd-warn", "Whole shop settings change on every PC of the shop."));
      box.appendChild(el("p", null, "Settings not in the file stay as they are. Yours are saved first, so you can put them back."));
      var acts = el("div", "sd-acts");
      var ok = btn("btn-navy inline", "Apply the shop setup", { id: "setupApply" }); ok.disabled = SETUP.busy;
      acts.appendChild(ok); acts.appendChild(btn("link", "Cancel", { id: "setupCancel" }));
      box.appendChild(acts);
      return box;
    }
    function setupDone(text, bad) { SETUP.busy = false; SETUP.note = text; SETUP.bad = !!bad; }
    function redrawSetup() { load().then(function () { var n = $("setupNote") || $("setupConfirm"); if (n) n.scrollIntoView({ block: "nearest" }); }); }
    function setupSave() {
      SETUP.busy = true; SETUP.note = null; SETUP.pending = null; redrawSetupButtons();
      send("settings.shopSetup.save", {}).then(function (res) {
        if (!res || res.cancelled) { SETUP.busy = false; redrawSetupButtons(); return; }
        if (res.error) { setupDone(res.error, true); redrawSetup(); return; }
        var t = "Saved " + (res.file || "the shop setup") + ": " + (res.count === 1 ? "1 setting." : (res.count || 0) + " settings.");
        if (res.leftOut) t += " " + (res.leftOut === 1 ? "1 folder inside your Windows user folder was" : res.leftOut + " folders inside your Windows user folder were") + " left out.";
        if (res.note) t += " " + res.note;
        setupDone(t, false); redrawSetup();
      });
    }
    function setupLoad() {
      SETUP.busy = true; SETUP.note = null; SETUP.pending = null; redrawSetupButtons();
      send("settings.shopSetup.load", {}).then(function (res) {
        if (!res || res.cancelled) { SETUP.busy = false; redrawSetupButtons(); return; }
        if (res.error) { setupDone(res.error, true); redrawSetup(); return; }
        SETUP.busy = false; SETUP.pending = res; redrawSetup();
      });
    }
    function setupApply() {
      var p = SETUP.pending; if (!p) return;
      SETUP.busy = true; redrawSetupButtons();
      send("settings.shopSetup.apply", { token: p.token }).then(function (res) {
        SETUP.pending = null;
        if (!res || res.error) { setupDone((res && res.error) || "The shop setup could not be applied. Nothing was changed.", true); redrawSetup(); return; }
        var d = res.date || p.date;
        var t = "The shop setup" + (d ? " from " + fmtDate(d) : "") + " was applied" +
          (res.applied != null ? ": " + (res.applied === 1 ? "1 setting changed." : res.applied + " settings changed.") : ".");
        if (res.backup !== false && res.applied !== 0) t += " The settings from before were saved; Put back the settings from before undoes it.";
        if (res.note) t += " " + res.note;
        setupDone(t, false); redrawSetup();
      });
    }
    function setupUndo() {
      var L = k.list(), ss = L && L.shopSetup, d = ss && ss.backupDate;
      if (!window.confirm("Put back the settings from before the last shop setup" + (d ? " (saved " + fmtDate(d) + ")" : "") + "?\n\n" +
                          "The settings the shop setup changed go back to what they were. Settings it did not touch stay as they are." + (shopState() !== "local" ? " Settings marked Whole shop change on every PC of the shop." : ""))) return;
      SETUP.busy = true; SETUP.pending = null; redrawSetupButtons();
      send("settings.shopSetup.undo", {}).then(function (res) {
        if (!res || res.error) { setupDone((res && res.error) || "The settings from before could not be put back.", true); redrawSetup(); return; }
        var t = "The settings from before were put back" + (res.restored != null ? ": " + (res.restored === 1 ? "1 setting." : res.restored + " settings.") : ".");
        if (res.note) t += " " + res.note;
        setupDone(t, false); redrawSetup();
      });
    }
    function redrawSetupButtons() { ["setupSave", "setupLoad", "setupUndo", "setupApply"].forEach(function (id) { var b = $(id); if (b) b.disabled = SETUP.busy; }); }
    function setupCancel() { SETUP.pending = null; SETUP.note = "Nothing was changed."; SETUP.bad = false; render(); }

    return { shopSetupRows: shopSetupRows, setupSave: setupSave, setupLoad: setupLoad, setupApply: setupApply,
             setupUndo: setupUndo, setupCancel: setupCancel };
  };
})();
