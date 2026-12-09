/* DeepCarve Settings docker: About and updates (owner, 2026-12-09: "every time Corel opens it checks the repo to see if
   it needs to update"). Its own tab, Updates, last in the row (2026-12-09: he could not find it as the last group of the
   Proofs tab). Loaded before settings.js (settings.html); settings.js calls DCSettings.updates(kit) once with its shared
   helpers and draws { special: "updates" } with rows(ctx).
   Host (Docker\SettingsDocker.cs, Updates\UpdateService.cs):
     toolSettings.list -> { ..., updates: { setUp, version, channel, checkOnStart, lastCheck, lastResult, state, available,
                                            notes, message, percent } }
     updates.status {} -> the same object; updates.checkNow {} -> the same object after a check;
     updates.set { checkOnStart } -> the same object;
     updates.install {} -> the same object (Update: downloads now, installs when CorelDRAW closes; the same action as the
       update prompt and the DeepCarve window's note); updates.cancel {} -> the same object (Cancel update).
   The state is asked again: once when the tab is drawn, every 1.5 s while a download runs or for 10 s after Update here,
   every 4 s while an update is ready and the tab is on screen (only this group's rows are redrawn). */
(function () {
  "use strict";
  var NS = window.DCSettings = window.DCSettings || {};
  var NOT_SET_UP = "Updates are not set up on this copy.";
  var FIND = " about deepcarve version updates update upgrade new version release";

  NS.updates = function (k) {
    var $ = k.$, el = k.el, btn = k.btn, send = k.send, baseRow = k.baseRow, nameEl = k.nameEl;
    var ST = null, busy = false, note = null, bad = false, notesOpen = false, poll = null, asking = false, clickedAt = 0;
    var CLICK_MS = 10000;   // after Update here: the button stays off and the state is asked again, even while it still reads "ready"

    function justClicked() { return clickedAt && Date.now() - clickedAt < CLICK_MS; }

    function now() { var L = k.list(); return ST || (L && L.updates) || { setUp: false, version: "", channel: "beta" }; }

    function when(iso) {
      if (!iso) return "";
      var t = new Date(iso);
      if (isNaN(t.getTime())) return String(iso);
      try { return t.toLocaleString("en-US", { month: "long", day: "numeric", year: "numeric", hour: "numeric", minute: "2-digit" }); }
      catch (e) { return t.toString(); }
    }
    function lastText(u) {
      if (!u.setUp) return NOT_SET_UP;
      if (busy) return "Checking...";
      if (!u.lastCheck) return "Last check: not yet.";
      return "Last check: " + when(u.lastCheck) + ": " + (u.lastResult || "");
    }

    // the update itself: ready (Update, What's new), downloading, waiting (Cancel update), or an error
    function fillState(box, u) {
      box.textContent = "";
      var st = u.setUp ? u.state : "off", ver = u.available || "";
      var line = null, acts = el("div", "sd-acts");
      if (st === "ready" && ver) {
        line = "DeepCarve " + ver + " is ready. Update installs it when you close CorelDRAW.";
        var ub = btn("btn-navy inline", "Update", { id: "updInstall", title: "Download it now; it installs when you close CorelDRAW (one Windows permission prompt)" });
        ub.disabled = !!justClicked();
        acts.appendChild(ub);
        if (String(u.notes || "").trim()) acts.appendChild(btn("btn-sec small", notesOpen ? "Hide what's new" : "What's new", { id: "updNotes" }));
      } else if (st === "downloading") {
        line = "Downloading DeepCarve " + ver + "... " + Math.max(0, Math.min(100, u.percent | 0)) + "%";
      } else if (st === "waiting") {
        line = "DeepCarve " + ver + " will install when you close CorelDRAW. Save your work as usual.";
        acts.appendChild(btn("btn-sec small", "Cancel update", { id: "updCancel", title: "Keep this version; nothing is installed" }));
      } else if (st === "error" && u.message) {
        var e = el("p", "sd-note bad", u.message); box.appendChild(e);
      }
      if (line) box.appendChild(el("p", "sd-note good", line));
      if (acts.childNodes.length) box.appendChild(acts);
      if (st !== "error" && u.message) box.appendChild(el("p", "sd-note", u.message));
      if (st === "ready" && notesOpen && String(u.notes || "").trim()) {
        var n = el("p", "sd-note", String(u.notes).trim()); n.style.whiteSpace = "pre-wrap"; box.appendChild(n);   // plain text, never HTML
      }
      box.hidden = !box.childNodes.length;
      watch(st);
    }

    function rows(ctx) {
      var u = now(), out = [];
      refresh();   // the tab is shown: Update may have been clicked in the prompt or the DeepCarve window meanwhile
      // the version
      var v = baseRow(ctx, null, "", "about deepcarve version beta updates release" + FIND);
      v.id = "updVersionRow";
      v.appendChild(nameEl("DeepCarve version " + (u.version || "unknown") + (u.channel === "stable" ? "" : " (beta)"), null,
        "The version of the DeepCarve add-on on this PC. During the beta every new round is offered as an update.", ctx, null));
      out.push(v);
      // an update that is ready, downloading or waiting for CorelDRAW to close
      var s = baseRow(ctx, null, "block", "update ready install when coreldraw closes cancel update what's new" + FIND);
      s.id = "updStateRow";
      var box = el("div"); box.id = "updState"; box.style.flexBasis = "100%";
      fillState(box, u);
      s.appendChild(box);
      out.push(s);
      // check when CorelDRAW opens
      var c = baseRow(ctx, null, "chk", "check for updates when coreldraw opens start automatic update" + FIND);
      var lab = el("label", "sd-chk"), cb = el("input");
      cb.type = "checkbox"; cb.id = "updOnStart"; cb.checked = u.checkOnStart !== false; cb.disabled = !u.setUp;
      lab.appendChild(cb);
      lab.appendChild(nameEl("Check for updates when CorelDRAW opens", null,
        "A little after CorelDRAW opens, DeepCarve looks for a newer version. When there is one, a small DeepCarve window asks you; it installs when you close CorelDRAW.", ctx, null));
      c.appendChild(lab);
      out.push(c);
      // check now, and the last result
      var r = baseRow(ctx, null, "block", "check now update last check result up to date ready not set up update server" + FIND);
      r.id = "updRow";
      var acts = el("div", "sd-acts");
      var b = btn("btn-sec small", busy ? "Checking..." : "Check now", { id: "updCheck", title: "Look for a newer DeepCarve now" });
      b.disabled = !u.setUp || busy;
      acts.appendChild(b);
      r.appendChild(acts);
      var last = el("p", "sd-note", lastText(u)); last.id = "updLast"; r.appendChild(last);
      if (note) { var n = el("p", "sd-note" + (bad ? " bad" : ""), note); r.appendChild(n); }
      out.push(r);
      return out;
    }

    function redraw() {
      var u = now(), b = $("updCheck"), last = $("updLast"), cb = $("updOnStart"), box = $("updState");
      if (b) { b.disabled = !u.setUp || busy; b.textContent = busy ? "Checking..." : "Check now"; }
      if (last) last.textContent = lastText(u);
      if (cb) { cb.checked = u.checkOnStart !== false; cb.disabled = !u.setUp; }
      if (box) fillState(box, u);
    }

    // the host does not push the state to this docker, so it is asked again: every 1.5 s while a download runs or just
    // after Update here, every 4 s while an update is ready and this tab is on screen (Update clicked in another place)
    function watch(st) {
      if (poll) return;
      var fast = st === "downloading" || justClicked();
      var box = $("updState");
      var shown = box && box.isConnected && box.getClientRects().length > 0;
      if (!fast && !(st === "ready" && shown)) return;
      poll = setTimeout(function () {
        poll = null;
        send("updates.status", {}).then(function (res) { if (res && !res.error) ST = res; redraw(); });
      }, fast ? 1500 : 4000);
    }

    // once when the tab is drawn: a fresh state, redrawn only if it changed
    function refresh() {
      if (asking) return;
      asking = true;
      send("updates.status", {}).then(function (res) {
        asking = false;
        if (!res || res.error) return;
        var was = now();
        ST = res;
        if (was.state !== res.state || was.available !== res.available || (was.percent | 0) !== (res.percent | 0)) redraw();
        else watch(res.setUp ? res.state : "off");   // the rows are on screen now: keep asking while it is ready
      });
    }

    function take(res) {
      if (!res || res.error) { note = (res && res.error) || "This did not work."; bad = true; k.render(); return; }
      ST = res; note = null; bad = false;
    }

    function checkNow() {
      if (busy) return;
      busy = true; redraw();
      send("updates.checkNow", {}).then(function (res) { busy = false; take(res); k.render(); });
    }

    function setOnStart(on) {
      send("updates.set", { checkOnStart: !!on }).then(function (res) { take(res); redraw(); });
    }

    function install() {
      if (justClicked()) return;
      clickedAt = Date.now();
      var b = $("updInstall"); if (b) b.disabled = true;
      send("updates.install", {}).then(function (res) {
        take(res);
        // the download starts in the background: ask again shortly so "Downloading..." shows
        if (res && !res.error && res.state === "ready") ST = Object.assign({}, res, { state: "downloading", percent: 0 });
        redraw();
      });
    }

    function cancel() {
      var b = $("updCancel"); if (b) b.disabled = true;
      send("updates.cancel", {}).then(function (res) { take(res); redraw(); });
    }

    function toggleNotes() { notesOpen = !notesOpen; redraw(); }

    return { rows: rows, checkNow: checkNow, setOnStart: setOnStart, install: install, cancel: cancel, toggleNotes: toggleNotes };
  };
})();
