/* DeepCarve Settings docker: About and updates (owner, 2026-12-09: "every time Corel opens it checks the repo to see if
   it needs to update"), the last group of the Proofs tab. Loaded before settings.js (settings.html); settings.js calls
   DCSettings.updates(kit) once with its shared helpers and draws { special: "updates" } with rows(ctx).
   Host (Docker\SettingsDocker.cs, Updates\UpdateService.cs):
     toolSettings.list -> { ..., updates: { setUp, version, channel, checkOnStart, lastCheck, lastResult, state, available } }
     updates.status {} -> the same object; updates.checkNow {} -> the same object after a check;
     updates.set { checkOnStart } -> the same object. */
(function () {
  "use strict";
  var NS = window.DCSettings = window.DCSettings || {};
  var NOT_SET_UP = "Updates are not set up on this copy.";

  NS.updates = function (k) {
    var $ = k.$, el = k.el, btn = k.btn, send = k.send, baseRow = k.baseRow, nameEl = k.nameEl;
    var ST = null, busy = false, note = null, bad = false;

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

    function rows(ctx) {
      var u = now(), out = [];
      // the version
      var v = baseRow(ctx, null, "", "about deepcarve version beta updates release");
      v.id = "updVersionRow";
      v.appendChild(nameEl("DeepCarve version " + (u.version || "unknown") + (u.channel === "stable" ? "" : " (beta)"), null,
        "The version of the DeepCarve add-on on this PC. During the beta every new round is offered as an update.", ctx, null));
      out.push(v);
      // check when CorelDRAW opens
      var c = baseRow(ctx, null, "chk", "check for updates when coreldraw opens start automatic update");
      var lab = el("label", "sd-chk"), cb = el("input");
      cb.type = "checkbox"; cb.id = "updOnStart"; cb.checked = u.checkOnStart !== false; cb.disabled = !u.setUp;
      lab.appendChild(cb);
      lab.appendChild(nameEl("Check for updates when CorelDRAW opens", null,
        "A little after CorelDRAW opens, DeepCarve looks for a newer version. When there is one, the DeepCarve window asks you; it installs when you close CorelDRAW.", ctx, null));
      c.appendChild(lab);
      out.push(c);
      // check now, and the last result
      var r = baseRow(ctx, null, "block", "check now update last check result up to date ready not set up update server");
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
      var u = now(), b = $("updCheck"), last = $("updLast"), cb = $("updOnStart");
      if (b) { b.disabled = !u.setUp || busy; b.textContent = busy ? "Checking..." : "Check now"; }
      if (last) last.textContent = lastText(u);
      if (cb) { cb.checked = u.checkOnStart !== false; cb.disabled = !u.setUp; }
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

    return { rows: rows, checkNow: checkNow, setOnStart: setOnStart };
  };
})();
